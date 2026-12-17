using MySql.Data.MySqlClient;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Worker;

internal static class SolarCompanyPurgeSchema
{
    private const string TenantColumn = "company_id";

    internal static async Task InstallAsync(TonniDb db, MySqlConnection sql, CancellationToken ct)
    {
        var company = db.Table("empresa");
        var preferences = db.Table("preferencia_usuario");
        var branches = db.Table("unidade");
        var receipt = db.Table("empresa_exclusao_solar");
        var byCompany = await ReadBusinessTablesAsync(db.Prefix, sql, ct);
        if (!byCompany.Contains(branches) || !byCompany.Contains(db.Table("fila_acesso")) || byCompany.Contains(receipt))
            throw new InvalidOperationException("A estrutura de escopo para exclusão de Energia Solar está incompleta.");

        var owned = byCompany.Append(company).ToHashSet(StringComparer.Ordinal);
        var references = await ReadReferencesAsync(db.Prefix, sql, ct);
        var foreign = references.FirstOrDefault(row => owned.Contains(row.Parent) &&
            (row.Schema != sql.Database || !owned.Contains(row.Child) &&
                (row.Child != preferences || row.Parent != branches || row.Column != "preferred_branch_id")));
        if (foreign is not null) throw new InvalidOperationException($"A dependência de {foreign.Child} precisa de tratamento antes da exclusão.");

        var nullableSelfLinks = new HashSet<(string Table, string Column)>
        {
            (db.Table("integracao_verificacao"), "previous_id"),
            (db.Table("revisao_documento_solar"), "based_on_id")
        };
        var selfLinks = references.Where(row => owned.Contains(row.Child) && row.Child == row.Parent && row.Column != row.ParentColumn)
            .Select(row => (Table: row.Child, row.Column)).ToHashSet();
        if (!selfLinks.SetEquals(nullableSelfLinks))
            throw new InvalidOperationException("As referências à própria tabela de Energia Solar precisam ser revisadas.");

        var deletes = DeleteOrder(owned, references).Where(table => table != company)
            .Select(table => $"DELETE FROM {Quote(table)} WHERE company_id = p_empresa;");
        var detach = nullableSelfLinks.OrderBy(row => row.Table, StringComparer.Ordinal)
            .Select(row => $"UPDATE {Quote(row.Table)} SET {Quote(row.Column)} = NULL WHERE company_id = p_empresa;");
        var statements = string.Join("\n", detach.Concat(deletes));
        var body = $"""
            CREATE PROCEDURE IF NOT EXISTS {Quote(db.Table(SolarCompanyPurge.Procedure))}(IN p_empresa CHAR(36), IN p_armazem_concluido BOOLEAN)
            SQL SECURITY DEFINER
            exclusao: BEGIN
                DECLARE v_encerrada DATETIME(6) DEFAULT NULL;
                DECLARE CONTINUE HANDLER FOR NOT FOUND SET v_encerrada = NULL;
                SELECT solar_closed_at INTO v_encerrada
                FROM {Quote(company)}
                WHERE id = p_empresa AND solar_closed_at <= UTC_TIMESTAMP(6) - INTERVAL {SolarCompanyRetention.Days} DAY
                FOR UPDATE SKIP LOCKED;

                IF v_encerrada IS NULL THEN
                    SELECT 0 AS concluiu;
                    LEAVE exclusao;
                END IF;
                IF (SELECT COUNT(*) FROM information_schema.columns
                    WHERE table_schema = DATABASE() AND LEFT(table_name, {db.Prefix.Length}) = '{db.Prefix}'
                        AND column_name = '{TenantColumn}') <> {byCompany.Count} THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Atualize a rotina de exclusão para a estrutura atual de Energia Solar.';
                END IF;

                IF EXISTS (SELECT 1 FROM {Quote(db.Table("anexo_chamado"))}
                    WHERE company_id = p_empresa AND BINARY LEFT(object_key, 33) <> BINARY CONCAT(REPLACE(LOWER(p_empresa), '-', ''), '/')) THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Um anexo da empresa tem chave fora do prefixo autorizado.';
                END IF;

                IF p_armazem_concluido THEN
                    UPDATE {Quote(preferences)} p
                    JOIN {Quote(branches)} u ON u.id = p.preferred_branch_id AND u.company_id = p_empresa
                    SET p.preferred_branch_id = NULL, p.version = p.version + 1;
                    {statements}
                    INSERT INTO {Quote(receipt)} (id, completed) VALUES (p_empresa, UTC_TIMESTAMP(6))
                    ON DUPLICATE KEY UPDATE completed = LEAST(completed, UTC_TIMESTAMP(6));
                    DELETE FROM {Quote(company)} WHERE id = p_empresa AND solar_closed_at = v_encerrada;
                END IF;
                SELECT 1 AS concluiu;
            END
            """;
        await using var install = new MySqlCommand(body, sql);
        await install.ExecuteNonQueryAsync(ct);
    }

    private static async Task<HashSet<string>> ReadBusinessTablesAsync(string prefix, MySqlConnection sql, CancellationToken ct)
    {
        const string query = """
            SELECT table_name FROM information_schema.columns
            WHERE table_schema = DATABASE() AND LEFT(table_name, @length) = @prefix AND column_name = @scope
            """;
        await using var command = new MySqlCommand(query, sql);
        command.Parameters.AddWithValue("@length", prefix.Length);
        command.Parameters.AddWithValue("@prefix", prefix);
        command.Parameters.AddWithValue("@scope", TenantColumn);
        await using var rows = await command.ExecuteReaderAsync(ct);
        var tables = new HashSet<string>(StringComparer.Ordinal);
        while (await rows.ReadAsync(ct)) tables.Add(rows.GetString(0));
        return tables;
    }

    private static async Task<IReadOnlyList<Reference>> ReadReferencesAsync(string prefix, MySqlConnection sql, CancellationToken ct)
    {
        const string query = """
            SELECT table_schema, table_name, column_name, referenced_table_name, referenced_column_name
            FROM information_schema.key_column_usage
            WHERE referenced_table_schema = DATABASE() AND LEFT(referenced_table_name, @length) = @prefix
            """;
        await using var command = new MySqlCommand(query, sql);
        command.Parameters.AddWithValue("@length", prefix.Length);
        command.Parameters.AddWithValue("@prefix", prefix);
        await using var rows = await command.ExecuteReaderAsync(ct);
        var references = new List<Reference>();
        while (await rows.ReadAsync(ct))
            references.Add(new Reference(rows.GetString(0), rows.GetString(1), rows.GetString(2), rows.GetString(3), rows.GetString(4)));
        return references;
    }

    private static IEnumerable<string> DeleteOrder(HashSet<string> owned, IReadOnlyList<Reference> references)
    {
        var remaining = owned.Order(StringComparer.Ordinal).ToList();
        var edges = references.Where(row => owned.Contains(row.Child) && owned.Contains(row.Parent) && row.Child != row.Parent)
            .Select(row => (row.Child, row.Parent)).Distinct().ToLookup(row => row.Parent, row => row.Child);
        while (remaining.Count > 0)
        {
            var next = remaining.FirstOrDefault(table => !edges[table].Any(remaining.Contains));
            if (next is null) throw new InvalidOperationException("Há um ciclo de chaves estrangeiras na exclusão de Energia Solar.");
            remaining.Remove(next);
            yield return next;
        }
    }

    private static string Quote(string name) =>
        name.Length > 0 && name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_')
            ? "`" + name + "`" : throw new InvalidOperationException("Identificador SQL inválido na exclusão de Energia Solar.");

    private sealed record Reference(string Schema, string Child, string Column, string Parent, string ParentColumn);
}
