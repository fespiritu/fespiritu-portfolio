namespace AppSec.Domain;

/// <summary>Qualitative rating shared by scanner severity and contextual priority.</summary>
public enum RiskLevel
{
    None = 0,
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4,
}

/// <summary>Triage lifecycle of a finding. See <see cref="TriageWorkflow"/> for the allowed moves.</summary>
public enum FindingStatus
{
    New = 0,
    Validated = 1,
    FalsePositive = 2,
    Assigned = 3,
    RemediationInProgress = 4,
    Closed = 5,
}

/// <summary>The kind of analysis that produced a finding.</summary>
public enum ScannerType
{
    /// <summary>Static application security testing: reads source code.</summary>
    Sast = 0,
    /// <summary>Dynamic application security testing: probes the running app.</summary>
    Dast = 1,
    /// <summary>Software composition analysis: checks third-party packages for known CVEs.</summary>
    Sca = 2,
    /// <summary>Secret detection: keys, passwords and tokens committed to source.</summary>
    Secrets = 3,
}

/// <summary>How a fix was confirmed before a finding is closed.</summary>
public enum VerificationMethod
{
    /// <summary>A later scan no longer reports the finding's fingerprint.</summary>
    Rescan = 0,
    /// <summary>An analyst confirmed the fix by hand and recorded how.</summary>
    Manual = 1,
}
