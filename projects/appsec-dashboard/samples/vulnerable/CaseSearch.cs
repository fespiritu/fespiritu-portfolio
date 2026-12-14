// TRAINING SAMPLE: deliberately vulnerable. Not compiled into the app. See README.md.
using System.Data.SqlClient;

namespace Samples.Vulnerable;

public sealed class CaseSearch(string connectionString)
{
    // TRUE POSITIVE (CWE-89): the name comes straight from the query string and is pasted into SQL.
    // Input like  x' OR '1'='1  returns every applicant.
    public List<string> SearchByName(string name)
    {
        using var connection = new SqlConnection(connectionString);
        connection.Open();
        var sql = "SELECT Id, FullName FROM dbo.Applicants WHERE FullName LIKE '%" + name + "%'";
        using var command = new SqlCommand(sql, connection);
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(1));
        }

        return names;
    }

    private static readonly Dictionary<string, string> SortColumns = new()
    {
        ["name"] = "FullName",
        ["received"] = "ReceivedDate",
        ["status"] = "StatusCode",
    };

    // FALSE POSITIVE (CWE-89 reported, not exploitable): the only concatenated text is a column
    // name looked up in a fixed allowlist; unknown keys fall back to a constant. User input never
    // reaches the SQL string, and the search value itself is a parameter.
    public List<string> SearchSorted(string name, string sortKey)
    {
        var column = SortColumns.GetValueOrDefault(sortKey, "FullName");
        using var connection = new SqlConnection(connectionString);
        connection.Open();
        var sql = "SELECT Id, FullName FROM dbo.Applicants WHERE FullName LIKE @name ORDER BY " + column;
        using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@name", "%" + name + "%");
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(1));
        }

        return names;
    }
}
