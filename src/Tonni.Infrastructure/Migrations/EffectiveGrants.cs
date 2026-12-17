using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Tonni.Infrastructure.Migrations;

[DbContext(typeof(TonniDb))]
[Migration("20261128162900_EffectiveGrants")]
public sealed class EffectiveGrants : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
        UPDATE vinculo SET permissions = ARRAY['clientes','relatorios','operacao','chamados']::text[]
        WHERE role = 'Administrador' AND cardinality(permissions) = 0;
        ALTER POLICY tenant_scope ON ordem_evento
          USING (company_id = nullif(current_setting('tonni.company', true), '')::uuid
              AND branch_id::text = any(string_to_array(current_setting('tonni.branches', true), ','))
              AND (NOT clinical OR branch_id::text = current_setting('tonni.clinical_branch', true)))
          WITH CHECK (company_id = nullif(current_setting('tonni.company', true), '')::uuid
              AND branch_id::text = any(string_to_array(current_setting('tonni.branches', true), ','))
              AND (NOT clinical OR branch_id::text = current_setting('tonni.clinical_branch', true)));
        """);

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
        ALTER POLICY tenant_scope ON ordem_evento
          USING (company_id = nullif(current_setting('tonni.company', true), '')::uuid
              AND branch_id::text = any(string_to_array(current_setting('tonni.branches', true), ','))
              AND (NOT clinical OR current_setting('tonni.clinical', true) = 'yes'))
          WITH CHECK (company_id = nullif(current_setting('tonni.company', true), '')::uuid
              AND branch_id::text = any(string_to_array(current_setting('tonni.branches', true), ','))
              AND (NOT clinical OR current_setting('tonni.clinical', true) = 'yes'));
        """);
}
