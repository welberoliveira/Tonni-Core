using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tonni.Infrastructure.Migrations;

[DbContext(typeof(TonniDb))]
[Migration("20261128162700_ScopePolicies")]
public sealed class ScopePolicies : Migration
{
    private const string Actor = "nullif(current_setting('tonni.actor', true), '')::uuid";
    private const string InCompany = "company_id = nullif(current_setting('tonni.company', true), '')::uuid";
    private const string InBranch = InCompany + " and branch_id::text = any(string_to_array(current_setting('tonni.branches', true), ','))";
    private const string Support = "current_setting('tonni.support', true) = 'yes'";
    private const string Identity = "(issuer = current_setting('tonni.issuer', true) and subject = current_setting('tonni.subject', true))";
    private const string Invite = "(token_hash = current_setting('tonni.invite', true) and lower(email) = lower(current_setting('tonni.email', true)))";

    protected override void Up(MigrationBuilder builder)
    {
        Table(builder, "usuario");
        Policy(builder, "usuario", "identity_select", "select", $"id = {Actor} or {Identity} or exists (select 1 from vinculo v where v.account_id = usuario.id)");
        Policy(builder, "usuario", "identity_insert", "insert", Identity);
        Policy(builder, "usuario", "identity_update", "update", Identity);
        Table(builder, "empresa");
        Policy(builder, "empresa", "company_read", "select", $"exists (select 1 from vinculo v where v.company_id = empresa.id and v.account_id = {Actor} and v.active)");
        Table(builder, "unidade");
        Policy(builder, "unidade", "branch_read", "select", $"{InCompany} or exists (select 1 from vinculo v where v.branch_id = unidade.id and v.account_id = {Actor} and v.active) or ({Support} and exists (select 1 from chamado c where c.branch_id = unidade.id))");
        Policy(builder, "unidade", "branch_write", "insert", InCompany);
        Table(builder, "vinculo");
        Policy(builder, "vinculo", "membership_read", "select", $"account_id = {Actor} or ({InBranch})");
        Policy(builder, "vinculo", "membership_write", "update", InBranch);
        Policy(builder, "vinculo", "membership_insert", "insert", $"({InBranch}) or (account_id = {Actor} and exists (select 1 from convite i where i.company_id = vinculo.company_id and i.branch_id = vinculo.branch_id and i.accepted is null and i.expires > now() and i.role = vinculo.role and i.permissions = vinculo.permissions and i.token_hash = current_setting('tonni.invite', true) and lower(i.email) = lower(current_setting('tonni.email', true))))");
        Table(builder, "convite");
        Policy(builder, "convite", "invitation_read", "select", $"({InBranch}) or {Invite}");
        Policy(builder, "convite", "invitation_write", "insert", InBranch);
        Policy(builder, "convite", "invitation_accept", "update", Invite);
        foreach (var table in new[] { "cliente", "config_fluxo" })
        {
            Table(builder, table);
            Policy(builder, table, "tenant_scope", "all", InCompany);
        }
        foreach (var table in new[] { "cliente_unidade", "ordem", "reserva", "estoque" })
        {
            Table(builder, table);
            Policy(builder, table, "tenant_scope", "all", InBranch);
        }
        Table(builder, "ordem_evento");
        Policy(builder, "ordem_evento", "tenant_scope", "all", $"({InBranch}) and (not clinical or current_setting('tonni.clinical', true) = 'yes')");
        foreach (var table in new[] { "chamado", "mensagem_chamado", "anexo_chamado", "historico_chamado" })
        {
            Table(builder, table);
            Policy(builder, table, "ticket_scope", "all", $"({InBranch}) or ({Support})");
        }
        Table(builder, "auditoria");
        Policy(builder, "auditoria", "audit_read", "select", InBranch);
        Policy(builder, "auditoria", "audit_write", "insert", $"({InBranch}) or ({Support} and action like 'suporte.%')");
        Table(builder, "fila");
        Policy(builder, "fila", "dispatch_scope", "all", $"({InBranch}) or current_user::text ~ '^tonni_[a-z_]+_worker$'");

        builder.Sql("""
            CREATE EXTENSION IF NOT EXISTS btree_gist;
            ALTER TABLE reserva ADD CONSTRAINT reserva_periodo_valido CHECK (ends > starts);
            ALTER TABLE reserva ADD CONSTRAINT reserva_sem_sobreposicao EXCLUDE USING gist
                (company_id WITH =, branch_id WITH =, asset WITH =, daterange(starts, ends, '[)') WITH &&)
                WHERE (active);
            ALTER TABLE estoque ADD CONSTRAINT estoque_nao_negativo CHECK (balance >= 0);
            """);
    }

    protected override void Down(MigrationBuilder builder)
    {
        builder.Sql("""
            ALTER TABLE reserva DROP CONSTRAINT reserva_sem_sobreposicao;
            ALTER TABLE reserva DROP CONSTRAINT reserva_periodo_valido;
            ALTER TABLE estoque DROP CONSTRAINT estoque_nao_negativo;
            """);
        foreach (var table in new[] {"usuario","empresa","unidade","vinculo","convite","cliente","config_fluxo","cliente_unidade","ordem","ordem_evento","reserva","estoque","chamado","mensagem_chamado","anexo_chamado","historico_chamado","auditoria","fila"})
            builder.Sql($"ALTER TABLE {table} DISABLE ROW LEVEL SECURITY");
        builder.Sql("""
            DO $$ DECLARE p RECORD; BEGIN
              FOR p IN SELECT schemaname, tablename, policyname FROM pg_policies WHERE schemaname = 'public'
              AND tablename = ANY(ARRAY['usuario','empresa','unidade','vinculo','convite','cliente','config_fluxo','cliente_unidade','ordem','ordem_evento','reserva','estoque','chamado','mensagem_chamado','anexo_chamado','historico_chamado','auditoria','fila'])
              LOOP EXECUTE format('DROP POLICY %I ON %I.%I', p.policyname, p.schemaname, p.tablename); END LOOP;
            END $$;
            """);
    }

    private static void Table(MigrationBuilder builder, string table) =>
        builder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY");

    private static void Policy(MigrationBuilder builder, string table, string name, string command, string predicate)
    {
        var usingClause = command == "insert" ? "" : $" USING ({predicate})";
        var checkClause = command == "select" ? "" : $" WITH CHECK ({predicate})";
        builder.Sql($"CREATE POLICY {name} ON {table} FOR {command}{usingClause}{checkClause}");
    }
}
