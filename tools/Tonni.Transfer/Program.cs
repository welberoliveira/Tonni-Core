using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using MySql.Data.MySqlClient;
using Npgsql;
using Tonni.Modules;

var local = Environment.GetEnvironmentVariable("TONNI_LOCAL_DIR") ?? Path.GetFullPath(".tonni-local");
var sourceFile = Environment.GetEnvironmentVariable("TONNI_POSTGRES_CONNECTIONS") ?? Path.Combine(local, "connections.json");
using var sourceSettings = JsonDocument.Parse(await File.ReadAllTextAsync(sourceFile));
var targetSettings = new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TONNI_LOCAL_MYSQL")
    ?? throw new InvalidOperationException("Configure TONNI_LOCAL_MYSQL."));
targetSettings.Database = "tonni_core";
var tables = new[] { "usuario", "empresa", "unidade", "vinculo", "convite", "cliente", "cliente_unidade", "ordem",
    "ordem_evento", "config_fluxo", "reserva", "estoque", "chamado", "mensagem_chamado", "anexo_chamado", "historico_chamado", "auditoria", "fila" };
var verifyOnly = args.Contains("--verify");
var report = new Dictionary<string,Dictionary<string,int>>();
await using var target = new MySqlConnection(targetSettings.ConnectionString);
await target.OpenAsync();
await using var transaction = await target.BeginTransactionAsync();
foreach (var product in Products.All)
{
    var layout = new Dictionary<string,int>();
    await using var source = new NpgsqlConnection(sourceSettings.RootElement.GetProperty(product.Slug).GetProperty("Migration").GetString());
    await source.OpenAsync();
    await using var consistent = await source.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
    foreach (var table in tables)
    {
        var name = product.TablePrefix + table;
        if (!verifyOnly)
        {
            await using var check = new MySqlCommand($"SELECT 1 FROM `{name}` LIMIT 1", target, transaction);
            if (await check.ExecuteScalarAsync() is not null)
                throw new InvalidOperationException($"Tabela de destino {name} já contém dados, use --verify.");
        }
        await using var read = new NpgsqlCommand($"SELECT * FROM \"{table}\" ORDER BY id", source, consistent);
        await using var rows = await read.ExecuteReaderAsync();
        var count = rows.FieldCount;
        var columns = Enumerable.Range(0, count).Select(rows.GetName).ToArray();
        var kinds = Enumerable.Range(0, count).Select(rows.GetDataTypeName).ToArray();
        var sourceRows = new List<object?[]>();
        while (await rows.ReadAsync())
        {
            var values = new object?[count];
            for (var i = 0; i < count; i++)
                if (!await rows.IsDBNullAsync(i))
                    values[i] = kinds[i] == "date" ? rows.GetFieldValue<DateOnly>(i) : rows.GetValue(i);
            sourceRows.Add(values);
        }
        await rows.CloseAsync();
        var fields = string.Join(", ", columns.Select(column => $"`{column}`"));
        if (!verifyOnly)
        {
            var parameters = string.Join(", ", Enumerable.Range(0, count).Select(i => $"@p{i}"));
            await using var insert = new MySqlCommand($"INSERT INTO `{name}` ({fields}) VALUES ({parameters})", target, transaction);
            for (var i = 0; i < count; i++) insert.Parameters.AddWithValue($"@p{i}", DBNull.Value);
            foreach (var values in sourceRows)
            {
                for (var i = 0; i < count; i++) insert.Parameters[i].Value = ConvertForMySql(values[i]);
                await insert.ExecuteNonQueryAsync();
            }
        }

        await using var compare = new MySqlCommand($"SELECT {fields} FROM `{name}` ORDER BY id", target, transaction);
        await using var copied = await compare.ExecuteReaderAsync();
        foreach (var values in sourceRows)
        {
            if (!await copied.ReadAsync()) throw new InvalidOperationException($"Linha ausente em {name}.");
            for (var i = 0; i < count; i++)
            {
                var actual = copied.IsDBNull(i) ? null : copied.GetValue(i);
                if (!Equal(values[i], actual, kinds[i]))
                    throw new InvalidOperationException($"Valor divergente em {name}.{columns[i]}.");
            }
        }
        if (await copied.ReadAsync()) throw new InvalidOperationException($"Linha extra em {name}.");
        layout[table] = sourceRows.Count;
    }
    await consistent.CommitAsync();
    report[product.Slug] = layout;
    Console.WriteLine($"{product.Slug} · {layout.Count} tabelas · {layout.Values.Sum()} linhas conferidas campo a campo");
}
await transaction.CommitAsync();
await File.WriteAllTextAsync(Path.Combine(local,"mysql-transfer-report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

static object ConvertForMySql(object? value) => value switch
{
    null => DBNull.Value,
    Guid guid => guid.ToString(),
    DateOnly date => date.ToDateTime(TimeOnly.MinValue),
    DateTimeOffset offset => offset.UtcDateTime,
    string[] array => JsonSerializer.Serialize(array),
    _ => value
};
static bool Equal(object? source, object? target, string kind)
{
    if (source is null || target is null) return source is null && target is null;
    if (source is string[] array) return array.SequenceEqual(JsonSerializer.Deserialize<string[]>(Convert.ToString(target)!)!);
    if (kind is "json" or "jsonb")
    {
        using var left = JsonDocument.Parse(Convert.ToString(source)!);
        using var right = JsonDocument.Parse(Convert.ToString(target)!);
        return JsonElement.DeepEquals(left.RootElement, right.RootElement);
    }
    if (source is DateOnly date) return target is DateTime day && date == DateOnly.FromDateTime(day);
    if (source is DateTime dateTime) return target is DateTime moment && moment.Ticks == dateTime.Ticks;
    if (source is DateTimeOffset offset) return target is DateTime utc && utc.Ticks == offset.UtcTicks;
    if (source is Guid guid) return Guid.TryParse(target.ToString(),out var copied) && copied == guid;
    if (source is bool flag) return Convert.ToBoolean(target, CultureInfo.InvariantCulture) == flag;
    return Convert.ToString(source, CultureInfo.InvariantCulture) == Convert.ToString(target, CultureInfo.InvariantCulture);
}
