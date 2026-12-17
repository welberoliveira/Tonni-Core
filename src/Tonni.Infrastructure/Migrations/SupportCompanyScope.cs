using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace Tonni.Infrastructure.Migrations;

[DbContext(typeof(TonniDb))]
[Migration("20261128162800_SupportCompanyScope")]
public sealed class SupportCompanyScope : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
        ALTER POLICY company_read ON empresa USING (
          exists (select 1 from vinculo v where v.company_id = empresa.id
            and v.account_id = nullif(current_setting('tonni.actor', true), '')::uuid and v.active)
          or (current_setting('tonni.support', true) = 'yes'
              and exists (select 1 from chamado c where c.company_id = empresa.id))
        );
        """);

    protected override void Down(MigrationBuilder builder) => builder.Sql("""
        ALTER POLICY company_read ON empresa USING (
          exists (select 1 from vinculo v where v.company_id = empresa.id
            and v.account_id = nullif(current_setting('tonni.actor', true), '')::uuid and v.active)
        );
        """);
}
