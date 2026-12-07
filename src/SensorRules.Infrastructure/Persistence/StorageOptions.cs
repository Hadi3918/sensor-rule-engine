using Microsoft.Data.Sqlite;

namespace SensorRules.Infrastructure.Persistence;

/// <summary>Where data is stored, bound from the <c>SensorRules</c> configuration section.</summary>
public sealed class StorageOptions
{
    public const string Section = "SensorRules";

    /// <summary>SQLite database file; a relative path is resolved from the working directory.</summary>
    public string DatabasePath { get; set; } = "data/sensor-rules.db";

    /// <summary>Connection string for <see cref="DatabasePath"/>; creates the containing folder if needed.</summary>
    public string ToConnectionString()
    {
        var fullPath = Path.GetFullPath(DatabasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        return new SqliteConnectionStringBuilder { DataSource = fullPath }.ToString();
    }
}