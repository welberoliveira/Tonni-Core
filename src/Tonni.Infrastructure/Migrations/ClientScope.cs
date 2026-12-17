using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Tonni.Infrastructure.Migrations;

[DbContext(typeof(TonniDb))]
[Migration("20261128163100_ClientScope")]
public sealed class ClientScope : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
        UPDATE vinculo SET permissions = array_append(permissions, 'financeiro')
        WHERE role = 'Administrador' AND NOT ('financeiro' = ANY(permissions));
        CREATE UNIQUE INDEX cliente_sem_documento_unico ON cliente (company_id, lower(name)) WHERE tax_id IS NULL;
        ALTER POLICY branch_read ON unidade USING (
            exists (select 1 from vinculo v where v.branch_id = unidade.id
                and v.account_id = nullif(current_setting('tonni.actor', true), '')::uuid and v.active)
            or (current_setting('tonni.support', true) = 'yes'
                and exists(select 1 from chamado c where c.branch_id = unidade.id))
        );
        """);

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
        DROP INDEX cliente_sem_documento_unico;
        ALTER POLICY branch_read ON unidade USING (
            company_id = nullif(current_setting('tonni.company', true), '')::uuid
            or exists (select 1 from vinculo v where v.branch_id = unidade.id
                and v.account_id = nullif(current_setting('tonni.actor', true), '')::uuid and v.active)
            or (current_setting('tonni.support', true) = 'yes'
                and exists(select 1 from chamado c where c.branch_id = unidade.id))
        );
        """);
}
