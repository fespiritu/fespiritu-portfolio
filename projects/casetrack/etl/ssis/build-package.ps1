<#
.SYNOPSIS
  Builds ImportApplications.dtsx with the SSIS object model (the same API the Visual Studio designer uses).

.DESCRIPTION
  The package is committed, so you only need this to change it. Building it from code keeps the design
  reviewable in one place instead of in thousands of lines of designer XML.

  Package (control flow):
    1. Clear unclaimed staging rows   Execute SQL: DELETE rows a failed earlier run left behind
    2. Load CSV to staging            Data Flow: Flat File Source -> OLE DB Destination (fast load)
                                      into etl.ApplicationStaging, every column as text
    3. Validate and merge             Execute SQL: EXEC etl.usp_Applications_Merge ?   (parameter bound
                                      to User::SourceName, never concatenated into the SQL)

  Needs Windows PowerShell 5.1 (the SSIS runtime is .NET Framework), SQL Server Integration Services
  and the Microsoft OLE DB Driver 19 for SQL Server. -SsisVersion 17 is SQL Server 2025; use 16 to
  build on a SQL Server 2022 machine (a complete SSIS 2022 install is needed for that).

.EXAMPLE
  powershell -File build-package.ps1
#>
[CmdletBinding()]
param(
    [ValidateSet('16', '17')] [string] $SsisVersion = '17',
    [string] $SqlServer = '.',
    [string] $SampleFile,
    [string] $OutFile
)

$ErrorActionPreference = 'Stop'
if (-not $SampleFile) { $SampleFile = Join-Path $PSScriptRoot 'sample-data\applications-2026-12.csv' }
if (-not $OutFile) { $OutFile = Join-Path $PSScriptRoot 'ImportApplications.dtsx' }
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Run this with Windows PowerShell 5.1 (powershell.exe): the SSIS object model is .NET Framework only.' }

$v = "v4.0_$SsisVersion.0.0.0__89845dcd8080cc91"
$gac = "$env:windir\Microsoft.NET\assembly"
$sqlRoot = "$env:ProgramFiles\Microsoft SQL Server\${SsisVersion}0"
$refs = @(
    "$gac\GAC_MSIL\Microsoft.SqlServer.ManagedDTS\$v\Microsoft.SqlServer.ManagedDTS.dll",
    "$gac\GAC_MSIL\Microsoft.SqlServer.DTSPipelineWrap\$v\Microsoft.SqlServer.DTSPipelineWrap.dll",
    "$gac\GAC_64\Microsoft.SqlServer.DTSRuntimeWrap\$v\Microsoft.SqlServer.DTSRuntimeWrap.dll",
    "$sqlRoot\DTS\Tasks\Microsoft.SqlServer.SQLTask.dll"
)
foreach ($r in $refs) { if (-not (Test-Path $r)) { throw "SSIS $SsisVersion is not installed here (missing $r)." } }

Add-Type -ReferencedAssemblies $refs -TypeDefinition @'
using System;
using Microsoft.SqlServer.Dts.Runtime;
using Microsoft.SqlServer.Dts.Pipeline.Wrapper;
using Microsoft.SqlServer.Dts.Tasks.ExecuteSQLTask;
using RW = Microsoft.SqlServer.Dts.Runtime.Wrapper;

public static class CaseTrackPackageBuilder
{
    // Same order and names as the CSV header and etl.ApplicationStaging.
    static readonly string[] Columns = { "CaseNumber", "FirstName", "LastName", "Ssn", "DateOfBirth", "ZipCode",
                                         "ProgramCode", "OfficeCode", "SubmittedOn", "HouseholdSize", "MonthlyIncome" };
    static int Width(string c) { return c == "FirstName" || c == "LastName" ? 100 : 50; }

    public static string Build(string sqlServer, string sampleFile)
    {
        var pkg = new Package();
        pkg.Name = "ImportApplications";
        pkg.Description = "CaseTrack: load an applications CSV into staging, then validate and merge it with etl.usp_Applications_Merge.";
        pkg.CreatorName = "build-package.ps1";       // the default would record DOMAIN\user and the machine name
        pkg.CreatorComputerName = "build";
        pkg.ProtectionLevel = DTSProtectionLevel.DontSaveSensitive; // nothing sensitive is stored in the file

        // Variables: the file to load (set at run time with /Set) and the name recorded in etl.ImportLog.
        pkg.Variables.Add("SourceFile", false, "User", sampleFile);
        Variable sourceName = pkg.Variables.Add("SourceName", false, "User", "");
        sourceName.EvaluateAsExpression = true;
        sourceName.Expression = "RIGHT(@[User::SourceFile], FINDSTRING(REVERSE(@[User::SourceFile]) + \"\\\\\", \"\\\\\", 1) - 1)";

        // Connections. Windows authentication only: no passwords in the package.
        ConnectionManager db = pkg.Connections.Add("OLEDB");
        db.Name = "CaseTrack";
        db.ConnectionString = "Data Source=" + sqlServer + ";Initial Catalog=CaseTrack;Provider=MSOLEDBSQL19;Integrated Security=SSPI;Use Encryption for Data=Optional;";

        ConnectionManager csv = pkg.Connections.Add("FLATFILE");
        csv.Name = "ApplicationsCsv";
        csv.ConnectionString = sampleFile;
        csv.Properties["Format"].SetValue(csv, "Delimited");
        csv.Properties["ColumnNamesInFirstDataRow"].SetValue(csv, true);
        csv.Properties["CodePage"].SetValue(csv, 65001);
        csv.Properties["Unicode"].SetValue(csv, false);
        csv.Properties["TextQualifier"].SetValue(csv, "\"");
        csv.Properties["HeaderRowDelimiter"].SetValue(csv, "\n");   // the repo stores text files with LF endings
        csv.SetExpression("ConnectionString", "@[User::SourceFile]");
        var ff = (RW.IDTSConnectionManagerFlatFile100)csv.InnerObject;
        for (int i = 0; i < Columns.Length; i++)
        {
            RW.IDTSConnectionManagerFlatFileColumn100 col = ff.Columns.Add();
            col.ColumnType = "Delimited";
            col.ColumnDelimiter = i == Columns.Length - 1 ? "\n" : ",";
            col.TextQualified = true;
            col.DataType = RW.DataType.DT_WSTR;
            col.ColumnWidth = Width(Columns[i]);
            col.MaximumWidth = Width(Columns[i]);
            ((RW.IDTSName100)col).Name = Columns[i];
        }

        // 1. Clear rows an earlier failed run left unclaimed (the merge claims rows by stamping a batch id).
        TaskHost clear = (TaskHost)pkg.Executables.Add("STOCK:SQLTask");
        clear.Name = "Clear unclaimed staging rows";
        var clearSql = (ExecuteSQLTask)clear.InnerObject;
        clearSql.Connection = db.ID;
        clearSql.SqlStatementSource = "DELETE FROM etl.ApplicationStaging WHERE BatchId IS NULL;";

        // 2. Data flow: CSV -> staging.
        TaskHost flow = (TaskHost)pkg.Executables.Add("STOCK:PipelineTask");
        flow.Name = "Load CSV to staging";
        var pipe = (MainPipe)flow.InnerObject;

        IDTSComponentMetaData100 src = pipe.ComponentMetaDataCollection.New();
        src.ComponentClassID = "Microsoft.FlatFileSource";
        CManagedComponentWrapper srcDesign = src.Instantiate();
        srcDesign.ProvideComponentProperties();
        src.Name = "Applications CSV";
        src.RuntimeConnectionCollection[0].ConnectionManager = DtsConvert.GetExtendedInterface(csv);
        src.RuntimeConnectionCollection[0].ConnectionManagerID = csv.ID;
        srcDesign.AcquireConnections(null);
        srcDesign.ReinitializeMetaData();
        srcDesign.ReleaseConnections();

        IDTSComponentMetaData100 dst = pipe.ComponentMetaDataCollection.New();
        dst.ComponentClassID = "Microsoft.OLEDBDestination";
        CManagedComponentWrapper dstDesign = dst.Instantiate();
        dstDesign.ProvideComponentProperties();
        dst.Name = "ApplicationStaging table";
        dst.RuntimeConnectionCollection[0].ConnectionManager = DtsConvert.GetExtendedInterface(db);
        dst.RuntimeConnectionCollection[0].ConnectionManagerID = db.ID;
        dstDesign.SetComponentProperty("AccessMode", 3);                // table, fast load
        dstDesign.SetComponentProperty("OpenRowset", "[etl].[ApplicationStaging]");
        dstDesign.SetComponentProperty("FastLoadOptions", "CHECK_CONSTRAINTS");
        dstDesign.AcquireConnections(null);
        dstDesign.ReinitializeMetaData();
        dstDesign.ReleaseConnections();

        IDTSPath100 path = pipe.PathCollection.New();
        path.AttachPathAndPropagateNotifications(src.OutputCollection[0], dst.InputCollection[0]);

        IDTSInput100 input = dst.InputCollection[0];
        IDTSVirtualInput100 vInput = input.GetVirtualInput();
        foreach (IDTSVirtualInputColumn100 vCol in vInput.VirtualInputColumnCollection)
        {
            IDTSInputColumn100 inCol = dstDesign.SetUsageType(input.ID, vInput, vCol.LineageID, DTSUsageType.UT_READONLY);
            IDTSExternalMetadataColumn100 ext = input.ExternalMetadataColumnCollection[vCol.Name];
            dstDesign.MapInputColumn(input.ID, inCol.ID, ext.ID);
        }

        // 3. Validate and merge; the file name is passed as a bound parameter.
        TaskHost merge = (TaskHost)pkg.Executables.Add("STOCK:SQLTask");
        merge.Name = "Validate and merge";
        var mergeSql = (ExecuteSQLTask)merge.InnerObject;
        mergeSql.Connection = db.ID;
        mergeSql.SqlStatementSource = "EXEC etl.usp_Applications_Merge @SourceName = ?;";
        mergeSql.ResultSetType = ResultSetType.ResultSetType_None;
        IDTSParameterBinding p = (IDTSParameterBinding)mergeSql.ParameterBindings.Add();
        p.ParameterName = "0";
        p.DtsVariableName = "User::SourceName";
        p.ParameterDirection = ParameterDirections.Input;
        p.DataType = 130;      // OLE DB DBTYPE_WSTR (nvarchar)
        p.ParameterSize = 260;

        pkg.PrecedenceConstraints.Add(clear, flow);
        pkg.PrecedenceConstraints.Add(flow, merge);

        var events = new BuildEvents();
        DTSExecResult validation = pkg.Validate(null, null, events, null);
        if (validation != DTSExecResult.Success)
            throw new InvalidOperationException("Package validation failed:" + Environment.NewLine + events.Errors);

        string xml;
        pkg.SaveToXML(out xml, null);
        return xml;
    }

    sealed class BuildEvents : DefaultEvents
    {
        public string Errors = "";
        public override bool OnError(DtsObject source, int errorCode, string subComponent, string description,
                                     string helpFile, int helpContext, string idofInterfaceWithError)
        {
            Errors += "  " + subComponent + ": " + description + Environment.NewLine;
            return false;
        }
    }
}
'@

$xml = [CaseTrackPackageBuilder]::Build($SqlServer, (Resolve-Path $SampleFile).Path)
# Keep the committed file free of machine paths: the default source file becomes a relative path.
$xml = $xml.Replace((Resolve-Path $SampleFile).Path, 'sample-data\applications-2026-12.csv')
[IO.File]::WriteAllText($OutFile, $xml, (New-Object Text.UTF8Encoding $false))
Write-Host "Wrote $OutFile (SSIS $SsisVersion, validated against $SqlServer)"
