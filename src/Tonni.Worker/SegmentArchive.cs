using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;
using Tonni.Modules;

namespace Tonni.Worker;

internal static partial class SegmentArchive
{
    private sealed record KeyFile(string Name, string Sha256);
    private sealed record TableFile(string Name, string Definition, string[] Columns, ulong? Sequence, long Rows, string Sha256);
    private sealed record Manifest(int Format, string Product, int Schema, string Image, DateTimeOffset CreatedAt,
        string StructureSha256, string ObjectsSha256, KeyFile[] Keys, TableFile[] Tables);
    private sealed record Column(string Name, bool Binary);
    private sealed record Table(string Name, TableDefinition Definition, Column[] Columns, string[] PrimaryKey);
    private sealed record TableDefinition(string Sql, string Sha256, ulong? Sequence);
    private sealed record ForeignKey(string Child, string Parent, string Name);
    private sealed record Schema(int Version, Table[] Tables, Dictionary<ForeignKey, List<(string Child, string Parent)>> References);

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static async Task RunAsync(string command, CancellationToken ct)
    {
        var product = Products.Find(ObjectArchive.Need("TONNI_PRODUCT"))
            ?? throw new InvalidOperationException("Segmento desconhecido no backup.");
        var directory = Path.GetFullPath(ObjectArchive.Need("TONNI_ARCHIVE_DIRECTORY"));
        var settings = new MySqlConnectionStringBuilder(ObjectArchive.Need("TONNI_ARCHIVE_DATABASE"))
        {
            Pooling = false,
            CharacterSet = "utf8mb4"
        };
        if (settings.Database != "tonni_core")
            throw new InvalidOperationException("A conexão de recuperação deve selecionar tonni_core.");

        await using var db = new MySqlConnection(settings.ConnectionString);
        await db.OpenAsync(ct);
        await ExecuteAsync(db, null, "SET SESSION time_zone = '+00:00', sql_mode = 'STRICT_ALL_TABLES,NO_AUTO_VALUE_ON_ZERO,NO_ENGINE_SUBSTITUTION'", ct);
        var schema = await ReadSchemaAsync(db, product, ct);
        if (command == "--segment-backup")
            await BackupAsync(db, product, schema, directory, ct);
        else
            await RestoreAsync(db, product, schema, directory, command == "--segment-rehearse", ct);
    }

    private static async Task BackupAsync(MySqlConnection db, Product product, Schema schema, string directory, CancellationToken ct)
    {
        var keyDirectory = KeyDirectory();
        var keys = ReadKeyNames(keyDirectory);
        var image = ObjectArchive.Need("TONNI_ARCHIVE_IMAGE");
        var (storage, bucket) = ObjectArchive.Open("tonni-" + product.Slug);
        using var api = storage;
        RequireEmptyDirectory(directory);

        var rowsDirectory = Directory.CreateDirectory(Path.Combine(directory, "tabelas")).FullName;
        var tables = new List<TableFile>();
        await using (var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct))
        {
            foreach (var table in schema.Tables)
            {
                await using var file = new FileStream(RowPath(rowsDirectory, table.Name), FileMode.CreateNew);
                var (rows, digest) = await ReadRowsAsync(db, tx, table, table.Name, file, ct);
                tables.Add(new TableFile(table.Name, table.Definition.Sha256, table.Columns.Select(c => c.Name).ToArray(),
                    table.Definition.Sequence, rows, digest));
            }
            await tx.CommitAsync(ct);
        }

        var objectsDirectory = Path.Combine(directory, "arquivos");
        await ObjectArchive.ExportAsync(api, bucket, objectsDirectory, ct);
        var keyFiles = await CopyKeysAsync(keyDirectory, Path.Combine(directory, "chaves"), keys, ct);
        var structurePath = Path.Combine(directory, "estrutura.sql");
        await WriteStructureAsync(product, schema, structurePath, ct);
        var manifest = new Manifest(1, product.Slug, schema.Version, image, DateTimeOffset.UtcNow,
            await ObjectArchive.HashFileAsync(structurePath, ct),
            await ObjectArchive.HashFileAsync(Path.Combine(objectsDirectory, "manifest.json"), ct), keyFiles, [.. tables]);
        await using var output = new FileStream(Path.Combine(directory, "segmento.json"), FileMode.CreateNew);
        await JsonSerializer.SerializeAsync(output, manifest, Indented, ct);
        Console.WriteLine($"{product.Slug}: {tables.Count} tabelas, {tables.Sum(t => t.Rows)} linhas e {keyFiles.Length} arquivos de chaves no backup.");
    }

    private static async Task RestoreAsync(MySqlConnection db, Product product, Schema schema, string directory,
        bool rehearse, CancellationToken ct)
    {
        var objectsDirectory = Path.Combine(directory, "arquivos");
        var keysDirectory = Path.Combine(directory, "chaves");
        var rowsDirectory = Path.Combine(directory, "tabelas");
        await using var metadata = File.OpenRead(Path.Combine(directory, "segmento.json"));
        var manifest = await JsonSerializer.DeserializeAsync<Manifest>(metadata, cancellationToken: ct)
            ?? throw new InvalidDataException("Manifesto do segmento inválido.");
        if (manifest.Format != 1 || manifest.Product != product.Slug || manifest.Schema != schema.Version)
            throw new InvalidDataException("O produto ou a versão do esquema do backup diverge do destino.");
        if (manifest.Tables is null || !manifest.Tables.Select(t => (t.Name, t.Definition, Automatic: t.Sequence.HasValue))
            .SequenceEqual(schema.Tables.Select(t => (t.Name, t.Definition.Sha256, Automatic: t.Definition.Sequence.HasValue)))
            || manifest.Tables.Where((t, i) => t.Sequence is 0 || t.Rows < 0 || t.Columns is null
                || !t.Columns.SequenceEqual(schema.Tables[i].Columns.Select(c => c.Name))).Any())
            throw new InvalidDataException("As tabelas ou suas definições divergem do destino.");
        if (manifest.Keys is null || !manifest.Keys.Select(k => k.Name).SequenceEqual(ReadKeyNames(keysDirectory)))
            throw new InvalidDataException("A lista de chaves diverge do manifesto.");
        foreach (var key in manifest.Keys)
            await CheckHashAsync(Path.Combine(keysDirectory, key.Name), key.Sha256, ct);
        foreach (var entry in manifest.Tables)
            await CheckHashAsync(RowPath(rowsDirectory, entry.Name), entry.Sha256, ct);
        await CheckHashAsync(Path.Combine(directory, "estrutura.sql"), manifest.StructureSha256, ct);
        await CheckHashAsync(Path.Combine(objectsDirectory, "manifest.json"), manifest.ObjectsSha256, ct);
        await ObjectArchive.VerifyAsync(objectsDirectory, ct);

        var destination = schema.Tables.Select((table, index) => (table.Name, Target: rehearse ? $"tonni_recuperacao_{index}" : table.Name))
            .ToDictionary(entry => entry.Name, entry => entry.Target, StringComparer.Ordinal);
        var mirrors = new Dictionary<string, string>(StringComparer.Ordinal);
        var restoredKeys = rehearse ? null : KeyDirectory();
        if (rehearse)
        {
            foreach (var table in schema.Tables)
                await ExecuteAsync(db, null, $"CREATE TEMPORARY TABLE {Id(destination[table.Name])} LIKE {Id(table.Name)}", ct);
            foreach (var name in schema.References.Keys.Where(k => k.Child == k.Parent).Select(k => k.Parent).Distinct())
            {
                var mirror = destination[name] + "_pais";
                await ExecuteAsync(db, null, $"CREATE TEMPORARY TABLE {Id(mirror)} LIKE {Id(name)}", ct);
                mirrors.Add(name, mirror);
            }
        }
        else
        {
            await CheckEmptyTablesAsync(db, null, destination.Values, ct);
            RequireEmptyDirectory(restoredKeys!);
        }

        // ALTER TABLE commits implicitly. Set counters on the empty destination
        // before opening the data transaction. Keep the destination offline during recovery.
        foreach (var table in manifest.Tables)
            if (table.Sequence is { } sequence)
                await ExecuteAsync(db, null, FormattableString.Invariant($"ALTER TABLE {Id(destination[table.Name])} AUTO_INCREMENT = {sequence}"), ct);

        // Tables can contain cycles and self-references. Verify all foreign keys before commit.
        await ExecuteAsync(db, null, "SET SESSION foreign_key_checks = 0", ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!rehearse) await CheckEmptyTablesAsync(db, tx, destination.Values, ct);
        for (var i = 0; i < schema.Tables.Length; i++)
        {
            var table = schema.Tables[i];
            var entry = manifest.Tables[i];
            var target = destination[table.Name];
            await InsertRowsAsync(db, tx, table, target, RowPath(rowsDirectory, table.Name), ct);
            var (rows, digest) = await ReadRowsAsync(db, tx, table, target, null, ct);
            if (entry.Rows != rows || entry.Sha256 != digest)
                throw new InvalidDataException($"Os dados restaurados divergem em {table.Name}.");
            if (entry.Sequence is { } sequence && sequence != (await ReadDefinitionAsync(db, tx, target, true, ct)).Sequence)
                throw new InvalidDataException($"A próxima sequência diverge em {table.Name}.");
            if (mirrors.TryGetValue(table.Name, out var mirror))
            {
                var fields = string.Join(", ", table.Columns.Select(c => Id(c.Name)));
                await ExecuteAsync(db, tx, $"INSERT INTO {Id(mirror)} ({fields}) SELECT {fields} FROM {Id(target)}", ct);
            }
        }
        foreach (var (reference, columns) in schema.References)
        {
            var parent = reference.Child == reference.Parent && mirrors.TryGetValue(reference.Parent, out var mirror)
                ? mirror : destination[reference.Parent];
            var present = string.Join(" AND ", columns.Select(pair => $"c.{Id(pair.Child)} IS NOT NULL"));
            var match = string.Join(" AND ", columns.Select(pair => $"p.{Id(pair.Parent)} = c.{Id(pair.Child)}"));
            using var check = new MySqlCommand($"""
                SELECT 1 FROM {Id(destination[reference.Child])} c WHERE {present}
                AND NOT EXISTS (SELECT 1 FROM {Id(parent)} p WHERE {match}) LIMIT 1
                """, db, tx);
            if (await check.ExecuteScalarAsync(ct) is not null)
                throw new InvalidDataException($"Referência sem correspondente em {reference.Child}, chave {reference.Name}.");
        }

        if (restoredKeys is null)
            await tx.RollbackAsync(ct);
        else
        {
            var (storage, bucket) = ObjectArchive.Open("tonni-" + product.Slug);
            using var api = storage;
            await ObjectArchive.ImportAsync(api, bucket, objectsDirectory, ct);
            var restored = await CopyKeysAsync(keysDirectory, restoredKeys, manifest.Keys.Select(key => key.Name), ct);
            if (!restored.SequenceEqual(manifest.Keys))
                throw new InvalidDataException("As chaves restauradas divergem do backup.");
            await tx.CommitAsync(ct);
        }
        var action = rehearse ? "Ensaio em tabelas temporárias" : "Restauração";
        Console.WriteLine($"{action} de {product.Slug}: {manifest.Tables.Length} tabelas, {manifest.Tables.Sum(t => t.Rows)} linhas e {schema.References.Count} chaves estrangeiras conferidas. Imagem: {manifest.Image}.");
    }

    private static async Task<Schema> ReadSchemaAsync(MySqlConnection db, Product product, CancellationToken ct)
    {
        using var versionQuery = new MySqlCommand("SELECT version FROM tonni_schema WHERE segment = @product", db);
        versionQuery.Parameters.AddWithValue("@product", product.Slug);
        if (await versionQuery.ExecuteScalarAsync(ct) is not int version)
            throw new InvalidOperationException("Aplique a migração correspondente ao segmento antes da recuperação.");

        var layouts = new Dictionary<string, List<Column>>(StringComparer.Ordinal);
        var automatic = new HashSet<string>(StringComparer.Ordinal);
        using (var query = Scope(db, product, """
            SELECT c.TABLE_NAME, c.COLUMN_NAME, c.DATA_TYPE, c.EXTRA, t.ENGINE
              FROM information_schema.COLUMNS c
              JOIN information_schema.TABLES t ON c.TABLE_SCHEMA = t.TABLE_SCHEMA AND c.TABLE_NAME = t.TABLE_NAME
             WHERE c.TABLE_SCHEMA = DATABASE() AND LEFT(c.TABLE_NAME, @length) = @prefix
             ORDER BY c.TABLE_NAME, c.ORDINAL_POSITION
            """))
        await using (var rows = await query.ExecuteReaderAsync(ct))
            while (await rows.ReadAsync(ct))
            {
                var name = rows.GetString(0);
                if (rows.IsDBNull(4) || rows.GetString(4) != "InnoDB")
                    throw new InvalidOperationException($"A recuperação exige tabelas InnoDB. Confira {name}.");
                if (!layouts.TryGetValue(name, out var columns)) layouts.Add(name, columns = []);
                var extra = rows.GetString(3);
                if (extra is "STORED GENERATED" or "VIRTUAL GENERATED") continue;
                if (extra == "auto_increment") automatic.Add(name);
                var type = rows.GetString(2);
                var binary = type is "blob" or "tinyblob" or "mediumblob" or "longblob" or "binary" or "varbinary";
                if (!binary && type is not ("char" or "varchar" or "text" or "tinytext" or "mediumtext" or "longtext" or "json"
                    or "tinyint" or "smallint" or "mediumint" or "int" or "bigint" or "decimal" or "date" or "datetime" or "timestamp" or "time" or "year"))
                    throw new InvalidOperationException($"Tipo de coluna sem suporte no backup: {name}.{rows.GetString(1)}.");
                columns.Add(new Column(rows.GetString(1), binary));
            }

        using (var triggers = Scope(db, product, """
            SELECT COUNT(*) FROM information_schema.TRIGGERS
             WHERE TRIGGER_SCHEMA = DATABASE() AND LEFT(EVENT_OBJECT_TABLE, @length) = @prefix
            """))
            if (Convert.ToInt64(await triggers.ExecuteScalarAsync(ct)) != 0)
                throw new InvalidOperationException("A recuperação exige tabelas sem gatilhos.");

        var keys = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        using (var query = Scope(db, product, """
            SELECT TABLE_NAME, COLUMN_NAME FROM information_schema.STATISTICS
             WHERE TABLE_SCHEMA = DATABASE() AND LEFT(TABLE_NAME, @length) = @prefix AND INDEX_NAME = 'PRIMARY'
             ORDER BY TABLE_NAME, SEQ_IN_INDEX
            """))
        await using (var rows = await query.ExecuteReaderAsync(ct))
            while (await rows.ReadAsync(ct))
            {
                var name = rows.GetString(0);
                if (!keys.TryGetValue(name, out var columns)) keys.Add(name, columns = []);
                columns.Add(rows.GetString(1));
            }

        var references = new Dictionary<ForeignKey, List<(string Child, string Parent)>>();
        using (var query = Scope(db, product, """
            SELECT TABLE_NAME, REFERENCED_TABLE_NAME, CONSTRAINT_NAME, COLUMN_NAME, REFERENCED_COLUMN_NAME,
                   REFERENCED_TABLE_SCHEMA = DATABASE()
              FROM information_schema.KEY_COLUMN_USAGE
             WHERE TABLE_SCHEMA = DATABASE() AND LEFT(TABLE_NAME, @length) = @prefix AND REFERENCED_TABLE_NAME IS NOT NULL
             ORDER BY TABLE_NAME, CONSTRAINT_NAME, ORDINAL_POSITION
            """))
        await using (var rows = await query.ExecuteReaderAsync(ct))
            while (await rows.ReadAsync(ct))
            {
                var key = new ForeignKey(rows.GetString(0), rows.GetString(1), rows.GetString(2));
                if (rows.GetInt32(5) != 1 || !layouts.ContainsKey(key.Parent))
                    throw new InvalidOperationException($"A chave {key.Name} aponta para fora do segmento.");
                if (!references.TryGetValue(key, out var columns)) references.Add(key, columns = []);
                columns.Add((rows.GetString(3), rows.GetString(4)));
            }

        if (layouts.Count == 0 || layouts.Keys.Any(name => !keys.ContainsKey(name)))
            throw new InvalidOperationException("O esquema do segmento não tem tabelas com chaves primárias completas.");
        var tables = new List<Table>();
        foreach (var (name, columns) in layouts.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            var definition = await ReadDefinitionAsync(db, null, name, automatic.Contains(name), ct);
            tables.Add(new Table(name, definition, columns.OrderBy(column => column.Name, StringComparer.Ordinal).ToArray(), [.. keys[name]]));
        }
        return new Schema(version, [.. tables], references);
    }

    private static async Task<TableDefinition> ReadDefinitionAsync(MySqlConnection db,
        MySqlTransaction? tx, string table, bool automatic, CancellationToken ct)
    {
        using var query = new MySqlCommand($"SHOW CREATE TABLE {Id(table)}", db, tx);
        await using var rows = await query.ExecuteReaderAsync(ct);
        if (!await rows.ReadAsync(ct)) throw new InvalidOperationException($"Definição de {table} indisponível.");
        var ddl = rows.GetString(1);
        var end = ddl.LastIndexOf("\n) ", StringComparison.Ordinal);
        if (end < 0) throw new InvalidOperationException($"Definição de {table} inesperada.");
        var options = ddl[end..];
        var sequence = SequenceOption().Match(options);
        ulong? next = automatic ? sequence.Success ? ulong.Parse(sequence.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 1 : null;
        // A migration and a fresh install may emit equivalent definitions in a different order.
        var definitions = ddl[..end].Split('\n').Skip(1).Select(line => line.Trim().TrimEnd(','))
            .Where(line => !line.StartsWith("KEY ", StringComparison.Ordinal))
            .Select(line => DefinitionName().Replace(line, "$1"))
            .Order(StringComparer.Ordinal);
        var layout = string.Join('\n', definitions) + SequenceOption().Replace(options, "");
        return new TableDefinition(ddl, Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(layout))), next);
    }

    private static async Task WriteStructureAsync(Product product, Schema schema, string path, CancellationToken ct)
    {
        await using var file = new FileStream(path, FileMode.CreateNew);
        await using var sql = new StreamWriter(file, Utf8) { NewLine = "\n" };
        await sql.WriteLineAsync("""
            USE tonni_core;
            SET NAMES utf8mb4;
            SET SESSION foreign_key_checks = 0;
            CREATE TABLE IF NOT EXISTS tonni_schema (
                segment VARCHAR(40) PRIMARY KEY, version INT NOT NULL
            ) ENGINE=InnoDB;
            """.AsMemory(), ct);
        foreach (var table in schema.Tables)
            await sql.WriteLineAsync((table.Definition.Sql + ";").AsMemory(), ct);
        await sql.WriteLineAsync(FormattableString.Invariant(
            $"INSERT INTO tonni_schema (segment, version) VALUES ('{product.Slug}', {schema.Version});").AsMemory(), ct);
        await sql.WriteLineAsync("SET SESSION foreign_key_checks = 1;".AsMemory(), ct);
    }

    private static async Task<(long Rows, string Sha256)> ReadRowsAsync(MySqlConnection db, MySqlTransaction tx,
        Table table, string target, Stream? output, CancellationToken ct)
    {
        var fields = string.Join(", ", table.Columns.Select(c => c.Binary
            ? $"HEX({Id(c.Name)})" : $"HEX(CAST({Id(c.Name)} AS CHAR CHARACTER SET utf8mb4))"));
        var order = string.Join(", ", table.PrimaryKey.Select(Id));
        using var query = new MySqlCommand($"SELECT {fields} FROM {Id(target)} ORDER BY {order}", db, tx);
        await using var reader = await query.ExecuteReaderAsync(CommandBehavior.SequentialAccess, ct);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var values = new string?[table.Columns.Length];
        long count = 0;
        while (await reader.ReadAsync(ct))
        {
            for (var i = 0; i < values.Length; i++)
                values[i] = reader.IsDBNull(i) ? null : reader.GetString(i);
            var line = Utf8.GetBytes(JsonSerializer.Serialize(values) + "\n");
            digest.AppendData(line);
            if (output is not null) await output.WriteAsync(line, ct);
            count++;
        }
        return (count, Convert.ToHexString(digest.GetHashAndReset()));
    }

    private static async Task InsertRowsAsync(MySqlConnection db, MySqlTransaction tx, Table table, string target, string path, CancellationToken ct)
    {
        var fields = string.Join(", ", table.Columns.Select(c => Id(c.Name)));
        var parameters = string.Join(", ", table.Columns.Select((_, index) => $"@p{index}"));
        using var insert = new MySqlCommand($"INSERT INTO {Id(target)} ({fields}) VALUES ({parameters})", db, tx);
        for (var i = 0; i < table.Columns.Length; i++)
            insert.Parameters.Add($"@p{i}", table.Columns[i].Binary ? MySqlDbType.LongBlob : MySqlDbType.LongText);
        using var stream = new StreamReader(path, Utf8, detectEncodingFromByteOrderMarks: false);
        while (await stream.ReadLineAsync(ct) is { } line)
        {
            var values = JsonSerializer.Deserialize<string?[]>(line);
            if (values is null || values.Length != table.Columns.Length)
                throw new InvalidDataException($"Linha inválida no backup de {table.Name}.");
            for (var i = 0; i < values.Length; i++)
            {
                object value = DBNull.Value;
                if (values[i] is { } hex)
                {
                    var bytes = Convert.FromHexString(hex);
                    value = table.Columns[i].Binary ? bytes : Utf8.GetString(bytes);
                }
                insert.Parameters[i].Value = value;
            }
            if (await insert.ExecuteNonQueryAsync(ct) != 1)
                throw new InvalidDataException($"Linha não restaurada em {table.Name}.");
        }
    }

    private static async Task CheckEmptyTablesAsync(MySqlConnection db, MySqlTransaction? tx, IEnumerable<string> tables, CancellationToken ct)
    {
        foreach (var table in tables)
        {
            using var check = new MySqlCommand($"SELECT 1 FROM {Id(table)} LIMIT 1" + (tx is null ? "" : " FOR UPDATE"), db, tx);
            if (await check.ExecuteScalarAsync(ct) is not null)
                throw new InvalidOperationException($"A tabela de destino {table} já contém dados. Use um destino vazio ou execute o ensaio.");
        }
    }

    private static MySqlCommand Scope(MySqlConnection db, Product product, string sql)
    {
        var query = new MySqlCommand(sql, db);
        query.Parameters.AddWithValue("@prefix", product.TablePrefix);
        query.Parameters.AddWithValue("@length", product.TablePrefix.Length);
        return query;
    }

    private static async Task ExecuteAsync(MySqlConnection db, MySqlTransaction? tx, string sql, CancellationToken ct)
    {
        using var command = new MySqlCommand(sql, db, tx);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static void RequireEmptyDirectory(string directory)
    {
        if (Directory.CreateDirectory(directory).Attributes.HasFlag(FileAttributes.ReparsePoint)
            || Directory.EnumerateFileSystemEntries(directory).Any())
            throw new InvalidOperationException("Escolha uma pasta vazia e exclusiva para a operação.");
    }

    private static string[] ReadKeyNames(string directory)
    {
        var files = Directory.EnumerateFiles(directory, "*.xml").Select(path => new FileInfo(path)).ToArray();
        if (files.Length == 0 || files.Any(file => !KeyName().IsMatch(file.Name) || file.Attributes.HasFlag(FileAttributes.ReparsePoint)))
            throw new InvalidDataException("O diretório de chaves deve conter os arquivos de identidade do segmento.");
        return files.Select(file => file.Name).Order(StringComparer.Ordinal).ToArray();
    }

    private static async Task<KeyFile[]> CopyKeysAsync(string source, string target, IEnumerable<string> names, CancellationToken ct)
    {
        RequireEmptyDirectory(target);
        var result = new List<KeyFile>();
        foreach (var name in names)
        {
            var path = Path.Combine(target, name);
            await using (var input = File.OpenRead(Path.Combine(source, name)))
            await using (var output = new FileStream(path, FileMode.CreateNew))
                await input.CopyToAsync(output, ct);
            result.Add(new KeyFile(name, await ObjectArchive.HashFileAsync(path, ct)));
        }
        return [.. result];
    }

    private static async Task CheckHashAsync(string path, string expected, CancellationToken ct)
    {
        if (await ObjectArchive.HashFileAsync(path, ct) != expected)
            throw new InvalidDataException($"O arquivo {Path.GetFileName(path)} diverge do manifesto.");
    }

    private static string KeyDirectory() => Path.GetFullPath(ObjectArchive.Need("TONNI_KEY_DIRECTORY"));
    private static string RowPath(string directory, string table) => Path.Combine(directory, table + ".jsonl");
    private static string Id(string name) => "\u0060" + name.Replace("\u0060", "\u0060\u0060", StringComparison.Ordinal) + "\u0060";

    [GeneratedRegex(" AUTO_INCREMENT=([0-9]+)")]
    private static partial Regex SequenceOption();

    [GeneratedRegex("^(?:(CONSTRAINT|UNIQUE KEY) `[^`]+` )")]
    private static partial Regex DefinitionName();

    [GeneratedRegex(@"\A(?:key|revocation)-[a-zA-Z0-9-]+\.xml\z")]
    private static partial Regex KeyName();
}
