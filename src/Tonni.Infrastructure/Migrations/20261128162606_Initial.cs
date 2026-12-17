using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tonni.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "empresa",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    tax_id = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_empresa", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "usuario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    issuer = table.Column<string>(type: "text", nullable: false),
                    subject = table.Column<string>(type: "text", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_usuario", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cliente",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    tax_id = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cliente", x => x.id);
                    table.UniqueConstraint("AK_cliente_company_id_id", x => new { x.company_id, x.id });
                    table.ForeignKey(
                        name: "FK_cliente_empresa_company_id",
                        column: x => x.company_id,
                        principalTable: "empresa",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "config_fluxo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    rules = table.Column<string>(type: "jsonb", nullable: false),
                    document_title = table.Column<string>(type: "text", nullable: false),
                    created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_config_fluxo", x => x.id);
                    table.ForeignKey(
                        name: "FK_config_fluxo_empresa_company_id",
                        column: x => x.company_id,
                        principalTable: "empresa",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "unidade",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    city = table.Column<string>(type: "text", nullable: false),
                    headquarters = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_unidade", x => x.id);
                    table.UniqueConstraint("AK_unidade_company_id_id", x => new { x.company_id, x.id });
                    table.ForeignKey(
                        name: "FK_unidade_empresa_company_id",
                        column: x => x.company_id,
                        principalTable: "empresa",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "auditoria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    result = table.Column<string>(type: "text", nullable: false),
                    created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_auditoria", x => x.id);
                    table.ForeignKey(
                        name: "FK_auditoria_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "chamado",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject = table.Column<string>(type: "text", nullable: false),
                    category = table.Column<string>(type: "text", nullable: false),
                    priority = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chamado", x => x.id);
                    table.UniqueConstraint("AK_chamado_company_id_branch_id_id", x => new { x.company_id, x.branch_id, x.id });
                    table.ForeignKey(
                        name: "FK_chamado_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_chamado_usuario_author_id",
                        column: x => x.author_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cliente_unidade",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    address = table.Column<string>(type: "text", nullable: false),
                    contact = table.Column<string>(type: "text", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cliente_unidade", x => x.id);
                    table.UniqueConstraint("AK_cliente_unidade_company_id_branch_id_id", x => new { x.company_id, x.branch_id, x.id });
                    table.ForeignKey(
                        name: "FK_cliente_unidade_cliente_company_id_client_id",
                        columns: x => new { x.company_id, x.client_id },
                        principalTable: "cliente",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cliente_unidade_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "convite",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    token_hash = table.Column<string>(type: "text", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    permissions = table.Column<string[]>(type: "text[]", nullable: false),
                    expires = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    accepted = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_convite", x => x.id);
                    table.ForeignKey(
                        name: "FK_convite_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "estoque",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "text", nullable: false),
                    balance = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    price = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_estoque", x => x.id);
                    table.ForeignKey(
                        name: "FK_estoque_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fila",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    available = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    done = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    failed = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fila", x => x.id);
                    table.ForeignKey(
                        name: "FK_fila_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "vinculo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    permissions = table.Column<string[]>(type: "text[]", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vinculo", x => x.id);
                    table.ForeignKey(
                        name: "FK_vinculo_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_vinculo_usuario_account_id",
                        column: x => x.account_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "historico_chamado",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_historico_chamado", x => x.id);
                    table.ForeignKey(
                        name: "FK_historico_chamado_chamado_company_id_branch_id_ticket_id",
                        columns: x => new { x.company_id, x.branch_id, x.ticket_id },
                        principalTable: "chamado",
                        principalColumns: new[] { "company_id", "branch_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_historico_chamado_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mensagem_chamado",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author = table.Column<string>(type: "text", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    support = table.Column<bool>(type: "boolean", nullable: false),
                    created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mensagem_chamado", x => x.id);
                    table.UniqueConstraint("AK_mensagem_chamado_company_id_branch_id_id", x => new { x.company_id, x.branch_id, x.id });
                    table.ForeignKey(
                        name: "FK_mensagem_chamado_chamado_company_id_branch_id_ticket_id",
                        columns: x => new { x.company_id, x.branch_id, x.ticket_id },
                        principalTable: "chamado",
                        principalColumns: new[] { "company_id", "branch_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_mensagem_chamado_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_mensagem_chamado_usuario_author_id",
                        column: x => x.author_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ordem",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assigned_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "text", nullable: false),
                    step = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    workflow_version = table.Column<int>(type: "integer", nullable: false),
                    created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    due = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ordem", x => x.id);
                    table.UniqueConstraint("AK_ordem_company_id_branch_id_id", x => new { x.company_id, x.branch_id, x.id });
                    table.ForeignKey(
                        name: "FK_ordem_cliente_unidade_company_id_branch_id_client_unit_id",
                        columns: x => new { x.company_id, x.branch_id, x.client_unit_id },
                        principalTable: "cliente_unidade",
                        principalColumns: new[] { "company_id", "branch_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ordem_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ordem_usuario_assigned_id",
                        column: x => x.assigned_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "anexo_chamado",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    media_type = table.Column<string>(type: "text", nullable: false),
                    object_key = table.Column<string>(type: "text", nullable: false),
                    length = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_anexo_chamado", x => x.id);
                    table.ForeignKey(
                        name: "FK_anexo_chamado_mensagem_chamado_company_id_branch_id_message~",
                        columns: x => new { x.company_id, x.branch_id, x.message_id },
                        principalTable: "mensagem_chamado",
                        principalColumns: new[] { "company_id", "branch_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_anexo_chamado_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ordem_evento",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    result_version = table.Column<int>(type: "integer", nullable: false),
                    stage = table.Column<string>(type: "text", nullable: false),
                    clinical = table.Column<bool>(type: "boolean", nullable: false),
                    values = table.Column<string>(type: "jsonb", nullable: false),
                    evidence = table.Column<string>(type: "text", nullable: false),
                    created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ordem_evento", x => x.id);
                    table.ForeignKey(
                        name: "FK_ordem_evento_ordem_company_id_branch_id_order_id",
                        columns: x => new { x.company_id, x.branch_id, x.order_id },
                        principalTable: "ordem",
                        principalColumns: new[] { "company_id", "branch_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ordem_evento_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "reserva",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    asset = table.Column<string>(type: "text", nullable: false),
                    starts = table.Column<DateOnly>(type: "date", nullable: false),
                    ends = table.Column<DateOnly>(type: "date", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reserva", x => x.id);
                    table.ForeignKey(
                        name: "FK_reserva_ordem_company_id_branch_id_order_id",
                        columns: x => new { x.company_id, x.branch_id, x.order_id },
                        principalTable: "ordem",
                        principalColumns: new[] { "company_id", "branch_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_reserva_unidade_company_id_branch_id",
                        columns: x => new { x.company_id, x.branch_id },
                        principalTable: "unidade",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_anexo_chamado_company_id_branch_id_message_id",
                table: "anexo_chamado",
                columns: new[] { "company_id", "branch_id", "message_id" });

            migrationBuilder.CreateIndex(
                name: "IX_anexo_chamado_object_key",
                table: "anexo_chamado",
                column: "object_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_auditoria_company_id_branch_id_created",
                table: "auditoria",
                columns: new[] { "company_id", "branch_id", "created" });

            migrationBuilder.CreateIndex(
                name: "IX_chamado_author_id",
                table: "chamado",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "IX_chamado_company_id_branch_id_updated",
                table: "chamado",
                columns: new[] { "company_id", "branch_id", "updated" });

            migrationBuilder.CreateIndex(
                name: "IX_cliente_company_id_tax_id",
                table: "cliente",
                columns: new[] { "company_id", "tax_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cliente_unidade_company_id_branch_id_client_id",
                table: "cliente_unidade",
                columns: new[] { "company_id", "branch_id", "client_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cliente_unidade_company_id_client_id",
                table: "cliente_unidade",
                columns: new[] { "company_id", "client_id" });

            migrationBuilder.CreateIndex(
                name: "IX_config_fluxo_company_id_version",
                table: "config_fluxo",
                columns: new[] { "company_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_convite_company_id_branch_id",
                table: "convite",
                columns: new[] { "company_id", "branch_id" });

            migrationBuilder.CreateIndex(
                name: "IX_convite_token_hash",
                table: "convite",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_empresa_tax_id",
                table: "empresa",
                column: "tax_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_estoque_company_id_branch_id_code",
                table: "estoque",
                columns: new[] { "company_id", "branch_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fila_company_id_branch_id",
                table: "fila",
                columns: new[] { "company_id", "branch_id" });

            migrationBuilder.CreateIndex(
                name: "IX_fila_done_available",
                table: "fila",
                columns: new[] { "done", "available" });

            migrationBuilder.CreateIndex(
                name: "IX_historico_chamado_company_id_branch_id_ticket_id",
                table: "historico_chamado",
                columns: new[] { "company_id", "branch_id", "ticket_id" });

            migrationBuilder.CreateIndex(
                name: "IX_mensagem_chamado_author_id",
                table: "mensagem_chamado",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "IX_mensagem_chamado_company_id_branch_id_ticket_id",
                table: "mensagem_chamado",
                columns: new[] { "company_id", "branch_id", "ticket_id" });

            migrationBuilder.CreateIndex(
                name: "IX_mensagem_chamado_ticket_id_sequence",
                table: "mensagem_chamado",
                columns: new[] { "ticket_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ordem_assigned_id",
                table: "ordem",
                column: "assigned_id");

            migrationBuilder.CreateIndex(
                name: "IX_ordem_company_id_branch_id_client_unit_id",
                table: "ordem",
                columns: new[] { "company_id", "branch_id", "client_unit_id" });

            migrationBuilder.CreateIndex(
                name: "IX_ordem_evento_company_id_branch_id_order_id_actor_id_operati~",
                table: "ordem_evento",
                columns: new[] { "company_id", "branch_id", "order_id", "actor_id", "operation_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reserva_company_id_branch_id_order_id",
                table: "reserva",
                columns: new[] { "company_id", "branch_id", "order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_unidade_company_id",
                table: "unidade",
                column: "company_id",
                unique: true,
                filter: "headquarters");

            migrationBuilder.CreateIndex(
                name: "IX_usuario_issuer_subject",
                table: "usuario",
                columns: new[] { "issuer", "subject" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_vinculo_account_id",
                table: "vinculo",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_vinculo_company_id_branch_id_account_id",
                table: "vinculo",
                columns: new[] { "company_id", "branch_id", "account_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "anexo_chamado");

            migrationBuilder.DropTable(
                name: "auditoria");

            migrationBuilder.DropTable(
                name: "config_fluxo");

            migrationBuilder.DropTable(
                name: "convite");

            migrationBuilder.DropTable(
                name: "estoque");

            migrationBuilder.DropTable(
                name: "fila");

            migrationBuilder.DropTable(
                name: "historico_chamado");

            migrationBuilder.DropTable(
                name: "ordem_evento");

            migrationBuilder.DropTable(
                name: "reserva");

            migrationBuilder.DropTable(
                name: "vinculo");

            migrationBuilder.DropTable(
                name: "mensagem_chamado");

            migrationBuilder.DropTable(
                name: "ordem");

            migrationBuilder.DropTable(
                name: "chamado");

            migrationBuilder.DropTable(
                name: "cliente_unidade");

            migrationBuilder.DropTable(
                name: "usuario");

            migrationBuilder.DropTable(
                name: "cliente");

            migrationBuilder.DropTable(
                name: "unidade");

            migrationBuilder.DropTable(
                name: "empresa");
        }
    }
}
