using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Planlayici.Core;

/// <summary>Tabloların ortak yazım biçimi: kimlik, tarih ve parametre.</summary>
internal static class Sql
{
    private const string DateFormat = "yyyy-MM-dd";

    public static SqliteCommand Command(
        this SqliteTransaction transaction, string sql, params (string Name, object? Value)[] values)
    {
        var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in values)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    public static void Run(
        this SqliteTransaction transaction, string sql, params (string Name, object? Value)[] values)
    {
        using var command = transaction.Command(sql, values);
        command.ExecuteNonQuery();
    }

    public static string? TextOrNull(this SqliteDataReader reader, int column) =>
        reader.IsDBNull(column) ? null : reader.GetString(column);

    public static DateOnly? DateOrNull(this SqliteDataReader reader, int column) =>
        reader.TextOrNull(column) is { } text ? ParseDate(text) : null;

    public static string Text(DateTimeOffset moment) =>
        moment.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static DateTimeOffset? MomentOrNull(this SqliteDataReader reader, int column) =>
        reader.TextOrNull(column) is { } text
            ? DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
            : null;

    public static List<T> Rows<T>(
        this SqliteTransaction transaction, string sql, Func<SqliteDataReader, T> read, params (string, object?)[] values)
    {
        using var command = transaction.Command(sql, values);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    public static Guid Id(this SqliteDataReader reader, int column) => Guid.Parse(reader.GetString(column));

    public static string Key(Guid id) => id.ToString("D");

    public static string? Text(DateOnly? date) => date?.ToString(DateFormat, CultureInfo.InvariantCulture);

    public static DateOnly ParseDate(string text) =>
        DateOnly.ParseExact(text, DateFormat, CultureInfo.InvariantCulture);
}
