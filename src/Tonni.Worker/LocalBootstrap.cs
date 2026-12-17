using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using MySql.Data.MySqlClient;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Worker;

public static class LocalBootstrap
{
    private sealed record ProductConnections(string App, string Worker);

    public static async Task RunAsync(bool seed, CancellationToken ct)
    {
        var local = Environment.GetEnvironmentVariable("TONNI_LOCAL_DIR") ?? Path.GetFullPath(".tonni-local");
        Directory.CreateDirectory(local);
        var configuration = Path.Combine(local, "mysql-connections.json");
        var connections = File.Exists(configuration)
            ? JsonSerializer.Deserialize<Dictionary<string,ProductConnections>>(await File.ReadAllTextAsync(configuration, ct)) ?? [] : [];
        var root = new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("TONNI_LOCAL_MYSQL")
            ?? throw new InvalidOperationException("Configure TONNI_LOCAL_MYSQL com o acesso administrativo ao MySQL local."));
        var database = Environment.GetEnvironmentVariable("TONNI_LOCAL_DATABASE") ?? "tonni_core";
        if (database.Length is < 1 or > 64 || database.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
            throw new InvalidOperationException("Nome do banco de desenvolvimento inválido.");
        root.Database = "";
        await using var server = new MySqlConnection(root.ConnectionString);
        await server.OpenAsync(ct);
        await ExecuteAsync(server, $"CREATE DATABASE IF NOT EXISTS `{database}` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci", ct);
        root.Database = database;
        var fixturePath = Environment.GetEnvironmentVariable("TONNI_FIXTURES") ?? Path.GetFullPath("protótipo/assets/suporte");
        var expansion = ExpansionProducts.Enabled(Environment.GetEnvironmentVariable("TONNI_EXPANSION_MODE"));
        var available = (expansion ? Products.All.Concat(ExpansionProducts.All) : Products.All).ToArray();
        var requested = Environment.GetEnvironmentVariable("TONNI_LOCAL_PRODUCTS")?
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (requested.Any(slug => !available.Any(item => item.Slug == slug)))
            throw new InvalidOperationException("A seleção de segmentos contém um produto fora do ambiente configurado.");
        foreach (var product in available.Where(item => requested.Length == 0 || requested.Contains(item.Slug)))
        {
            await SchemaAsync(root.ConnectionString, product, ct);
            if (!connections.TryGetValue(product.Slug, out var pair))
            {
                string For(string role) => new MySqlConnectionStringBuilder(root.ConnectionString)
                { UserID = LocalServiceAccount(product, role), Password = Token() }.ConnectionString;
                connections[product.Slug] = pair = new ProductConnections(For("app"), For("worker"));
                await File.WriteAllTextAsync(configuration, JsonSerializer.Serialize(connections, new JsonSerializerOptions { WriteIndented = true }), ct);
            }

            var app = new MySqlConnectionStringBuilder(pair.App);
            var worker = new MySqlConnectionStringBuilder(pair.Worker);
            if (app.Database != database || worker.Database != database
                || app.UserID != LocalServiceAccount(product, "app") || worker.UserID != LocalServiceAccount(product, "worker"))
                throw new InvalidOperationException("Arquivo de conexões MySQL não corresponde ao segmento.");
            foreach (var role in new[] {app, worker})
            {
                var principal = Literal(role.UserID) + "@'localhost'";
                await ExecuteAsync(server, $"CREATE USER IF NOT EXISTS {principal} IDENTIFIED BY {Literal(role.Password)}", ct);
                await ExecuteAsync(server, $"ALTER USER {principal} IDENTIFIED BY {Literal(role.Password)}", ct);
            }

            async Task Grant(string rights, string role, params string[] tables)
            {
                foreach (var table in tables)
                    await ExecuteAsync(server, $"GRANT {rights} ON `{database}`.`{product.TablePrefix}{table}` TO {Literal(role)}@'localhost'", ct);
            }
            await Grant("SELECT, UPDATE", app.UserID, "empresa");
            await Grant("SELECT, INSERT, UPDATE", app.UserID, "unidade", "usuario", "vinculo", "convite", "cliente", "cliente_unidade", "ordem", "reserva", "estoque", "chamado", "cadastro_item");
            await Grant("SELECT, INSERT, UPDATE", app.UserID, "cliente_contato", "cliente_endereco");
            await Grant("SELECT, INSERT, UPDATE", app.UserID, "aparencia_empresa");
            await Grant("SELECT, INSERT, UPDATE", app.UserID, "modelo_documento");
            await Grant("SELECT, INSERT, UPDATE", app.UserID, "ordem_aprovacao");
            await Grant("SELECT, INSERT", app.UserID, "convite_unidade");
            await Grant("SELECT, INSERT, UPDATE", app.UserID, "perfil_permissao");
            await Grant("SELECT, INSERT", app.UserID, "modelo_revisao", "ordem_documento");
            await Grant("SELECT, INSERT", app.UserID, "auditoria", "ordem_evento", "mensagem_chamado", "anexo_chamado", "historico_chamado", "config_fluxo", "fila");
            await Grant("SELECT, INSERT, UPDATE", app.UserID, "integracao");
            await Grant("SELECT, INSERT", app.UserID, "integracao_verificacao");
            await Grant("SELECT", app.UserID, "integracao_tentativa");
            await Grant("SELECT", worker.UserID, "integracao", "unidade", "usuario", "vinculo");
            await Grant("SELECT, UPDATE", worker.UserID, "integracao_verificacao");
            await Grant("INSERT", worker.UserID, "integracao_tentativa");
            if (ExpansionProducts.Includes(product.Slug))
            {
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "modulo_registro");
                if (Tonni.Application.ExpansionTrials.Supports(product.Slug) &&
                    bool.TryParse(Environment.GetEnvironmentVariable("Tonni__Avaliacao__Habilitada"),out var trials) && trials)
                    await Grant("INSERT (`id`, `name`, `tax_id`, `version`)",app.UserID,"empresa");
                await Grant("SELECT, INSERT", app.UserID, "modulo_evento", "modulo_anexo");
                if (Tonni.Application.SenderDomain.Supports(product.Slug))
                {
                    await Grant("SELECT (`id`, `name`)", worker.UserID, "empresa");
                    await Grant("SELECT", worker.UserID, "modulo_registro");
                }
            }
            if (Tonni.Application.FiscalDocuments.Supports(product.Slug))
            {
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "fiscal_emitente", "nfse_envio");
                await Grant("SELECT", worker.UserID, "fiscal_rascunho", "fiscal_emitente");
                await Grant("SELECT, UPDATE", worker.UserID, "nfse_envio");
                await Grant("INSERT", worker.UserID, "auditoria");
            }
            if (product.Slug == "climatizacao")
            {
                await Grant("INSERT (`id`, `name`, `tax_id`, `version`)", app.UserID, "empresa");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "conta_propria_clima");
                await Grant("SELECT (`account_id`, `action`, `result`, `created`)", app.UserID, "auditoria_acesso");
                await Grant("SELECT, UPDATE (available, version)", app.UserID, "loja_placa_oferta");
                await Grant("SELECT, INSERT (id, company_id, branch_id, author_id, number, creation_fingerprint, created, recipient, postal_code, street, street_number, complement, district, city, state, total, revision, version), UPDATE (recipient, postal_code, street, street_number, complement, district, city, state, total, revision, version, cancelled)", app.UserID, "loja_placa_pedido");
                await Grant("SELECT, INSERT", app.UserID, "loja_placa_item", "loja_placa_evento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "nfse_configuracao", "nfse_serie");
                await Grant("SELECT", worker.UserID, "nfse_configuracao");
            }
            if (Tonni.Application.Nfe.Supports(product.Slug))
            {
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "nfe_envio");
                await Grant("SELECT, UPDATE", worker.UserID, "nfe_envio");
            }
            if (product.Slug == "agua-e-gas")
            {
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "preco_entrega", "fornecedor_entrega", "compra_entrega", "perfil_produto_entrega", WorkshopEmployee.WaterTable);
                await Grant("SELECT, INSERT", app.UserID, "movimento_entrega");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "custo_entrada_entrega");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "vasilhame_tipo", "vasilhame_comodato");
                await Grant("SELECT, INSERT, DELETE", app.UserID, "vasilhame_produto");
                await Grant("SELECT, INSERT", app.UserID, "vasilhame_movimento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "contrato_fornecimento");
                await Grant("SELECT, INSERT, UPDATE (`revoked`)", app.UserID, "documento_envio");
                await Grant("SELECT, UPDATE (`sent`)", worker.UserID, "documento_envio");
                await Grant("SELECT", worker.UserID, "vasilhame_comodato", "cliente_contato");
                await Grant("SELECT, INSERT", app.UserID, "contrato_fornecimento_ordem", "contrato_fornecimento_orcamento", "marca_documento_revisao");
                await Grant("SELECT", worker.UserID, "marca_documento_revisao");
                await Grant("SELECT (`account_id`, `action`, `result`)", app.UserID, "auditoria_acesso");
                await Grant("SELECT, INSERT", app.UserID, "contrato_fornecimento_cobranca");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "fiscal_rascunho");
                await Grant("SELECT, INSERT", app.UserID, "fiscal_tentativa");
                await Grant("SELECT", worker.UserID, "empresa", "cliente", "cliente_unidade", "contrato_fornecimento");
                await Grant("SELECT", worker.UserID, "conta_receber", "contrato_fornecimento_cobranca");
                await Grant("SELECT", worker.UserID, "ordem", "ordem_evento", "balcao_venda");
                await Grant("SELECT, INSERT", worker.UserID, "contrato_fornecimento_cobranca", "conta_receber", "conta_receber_parcela");
                await Grant("INSERT", worker.UserID, "auditoria", "fila");
                await Grant("UPDATE (`billing_job_id`)", worker.UserID, "contrato_fornecimento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "conta_receber", "conta_pagar", "caixa_lancamento", "caixa_fechamento");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "conta_receber_parcela", "conta_pagar_parcela");
                await Grant("SELECT, INSERT", app.UserID, "conta_receber_baixa", "conta_pagar_pagamento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "balcao_venda");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "pedido_publico_link", "pedido_publico_solicitacao");
                await Grant("SELECT, INSERT, DELETE", app.UserID, "pedido_publico_produto");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "rota_entrega");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "rota_entrega_parada");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "rota_entrega_fechamento", "anexo_pedido");
            }
            if (Tonni.Application.ReceivablePix.Supports(product.Slug))
            {
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "pix_configuracao");
                await Grant("SELECT, INSERT", app.UserID, "pix_cobranca");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "regua_receber");
                await Grant("SELECT", app.UserID, "regua_receber_envio");
                await Grant("SELECT", worker.UserID, "regua_receber");
                await Grant("SELECT, INSERT, UPDATE (`sent_at`, `skip_reason`)", worker.UserID, "regua_receber_envio");
                await Grant("SELECT (`company_id`, `branch_id`, `receivable_id`, `number`, `due_on`, `amount`, `received`)",
                    worker.UserID, "conta_receber_parcela");
                await Grant("INSERT", worker.UserID, "fila");
            }
            if (product.Slug == "extintores")
            {
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "ficha_extintor", "marca_documentos_oficina");
                await Grant("SELECT (`account_id`, `action`, `result`)", app.UserID, "auditoria_acesso");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "certificado_link");
                await Grant("SELECT, INSERT", app.UserID, "certificado_envio", "agenda_os_envio", "plano_recarga_envio");
                await Grant("SELECT, UPDATE (`sent`)", worker.UserID, "agenda_os_envio", "plano_recarga_envio");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `client_unit_id`, `asset_id`, `months`, `next_day`, `version`, `active`)", worker.UserID, "plano_recarga");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `code`, `active`, `version`)", worker.UserID, "cadastro_item");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `client_unit_id`)", worker.UserID, "ficha_extintor");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `client_unit_id`, `order_id`, `technician_id`, `kind`, `day`, `start_minute`, `duration`, `version`, `cancelled`)", worker.UserID, "agenda_oficina");
                await Grant("SELECT (`title`, `version`, `assigned_id`)", worker.UserID, "ordem");
                await Grant("SELECT, UPDATE (`sent`)", worker.UserID, "certificado_envio");
                await Grant("SELECT", worker.UserID, "certificado_link");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `order_id`, `kind`, `name`, `issued`)", worker.UserID, "ordem_documento");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `client_unit_id`, `sequence_number`, `archived`)", worker.UserID, "ordem");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `client_unit_id`, `name`, `email`, `phone`, `active`, `version`)", worker.UserID, "cliente_contato");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "rota_coleta", "transportadora_oficina");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "rota_coleta_parada");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "balcao_venda");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "balcao_venda_item");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "orcamento_oficina");
                await Grant("SELECT, INSERT, DELETE", app.UserID, "orcamento_oficina_item");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "servico_catalogo_oficina", "nfe_importacao_oficina", "despesa_recorrente_oficina");
                await Grant("SELECT, UPDATE (`job_id`, `version`)", worker.UserID, "despesa_recorrente_oficina");
                await Grant("SELECT, INSERT, UPDATE (`actor_id`, `job_id`, `status`, `message`, `updated`, `version`)", app.UserID, "nfe_inutilizacao");
                await Grant("SELECT, UPDATE (`status`, `message`, `protocol`, `request_xml`, `response_xml`, `updated`, `version`)", worker.UserID, "nfe_inutilizacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "modelo_acesso", "funcionario_oficina", "anexo_oficina", "auxiliar_oficina");
                await Grant("SELECT, INSERT", app.UserID, "convite_modelo_acesso", "tentativa_agenda_oficina");
                await Grant("SELECT", worker.UserID, "fornecedor_oficina");
                await Grant("SELECT, INSERT", worker.UserID, "conta_pagar");
                await Grant("INSERT", worker.UserID, "conta_pagar_parcela", "fila");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "fiscal_rascunho");
                await Grant("SELECT, INSERT", app.UserID, "fiscal_tentativa");
                await Grant("SELECT", worker.UserID, "empresa", "cliente", "cliente_unidade", "balcao_venda", "balcao_venda_item", "ordem_evento", "conta_receber");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "recebimento_oficina", "abertura_oficina");
                await Grant("SELECT (`company_id`, `branch_id`, `order_id`, `client_unit_id`, `address`)", worker.UserID, "abertura_oficina");
                await Grant("SELECT, INSERT", app.UserID, "recebimento_extintor");
                await Grant("SELECT, INSERT", app.UserID, "inspecao_extintor");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "agenda_oficina", "grupo_agenda_oficina", "visita_agenda_oficina");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "plano_recarga");
                await Grant("SELECT, INSERT", app.UserID, "plano_recarga_compromisso");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "material_oficina");
                await Grant("SELECT, INSERT", app.UserID, "servico_extintor", "material_oficina_movimento", "selo_extintor");
                await Grant("SELECT, INSERT", app.UserID, "inventario_oficina", "inventario_oficina_item");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "fornecedor_oficina", "compra_oficina");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "compra_oficina_item");
                await Grant("SELECT, INSERT", app.UserID, "compra_oficina_entrada");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "conta_pagar");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "conta_pagar_parcela");
                await Grant("SELECT, INSERT", app.UserID, "conta_pagar_pagamento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "conta_receber");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "conta_receber_parcela");
                await Grant("SELECT, INSERT", app.UserID, "conta_receber_baixa");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "caixa_lancamento", "caixa_fechamento");
            }
            if (product.Slug == "seguranca")
            {
                await Grant("SELECT", app.UserID, "assinatura_condicoes");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "frota_veiculo", "frota_uso", "frota_registro");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "pmoc_preventiva");
                await Grant("SELECT, INSERT", app.UserID, "pmoc_preventiva_emissao");
                await Grant("SELECT, INSERT, UPDATE (`status`, `cancelled_at`, `version`)", app.UserID, "assinatura_solicitacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "relatorio_visita_config");
                await Grant("SELECT, INSERT, UPDATE (`revoked`)", app.UserID, "relatorio_visita_entrega");
                await Grant("SELECT, UPDATE (`sent`)", worker.UserID, "relatorio_visita_entrega");
                await Grant("SELECT", worker.UserID, "relatorio_visita_config", "empresa", "cliente_unidade", "cliente_contato", "ordem");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `order_id`, `event_id`, `kind`, `name`, `issued`)", worker.UserID, "ordem_documento");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `order_id`, `stage`, `held`, `result_version`)", worker.UserID, "ordem_evento");
                await Grant("INSERT", worker.UserID, "auditoria");
                await Grant("SELECT, INSERT", app.UserID, "ocorrencia_reabertura", "importacao_clientes");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "equipamento_instalado", "servico_tecnico", "ordem_equipamento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "local_monitorado", "sistema_instalado", "ocorrencia", "peca", "checklist_modelo", "plano_preventivo", "visita_agendada");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "orcamento_tecnico");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "orcamento_tecnico_equipamento");
                await Grant("SELECT, INSERT", app.UserID, "orcamento_tecnico_evento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "contrato_manutencao");
                await Grant("SELECT, INSERT", app.UserID, "contrato_manutencao_evento", "contrato_manutencao_plano");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "conta_receber");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "conta_receber_parcela");
                await Grant("SELECT, INSERT", app.UserID, "conta_receber_baixa", "recebivel_origem");
                await Grant("SELECT, INSERT", app.UserID, "ocorrencia_acao", "peca_movimento", "checklist_revisao");
            }
            if (product.Slug == "dedetizacao")
            {
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_cadastro", "manejo_inspecao");
                await Grant("SELECT, INSERT", app.UserID, "manejo_local_revisao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_lote");
                await Grant("SELECT, INSERT", app.UserID, "manejo_movimento", "manejo_lote_arquivo");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_visita");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_recurso", "manejo_roteiro");
                await Grant("SELECT, INSERT, DELETE", app.UserID, "manejo_recurso_membro", "manejo_roteiro_parada");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_oportunidade", "manejo_orcamento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_conversa");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "captacao_formulario", "captacao_solicitacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_compra_produto", "manejo_servico_custo");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "conta_receber");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "conta_receber_parcela");
                await Grant("SELECT, INSERT", app.UserID, "conta_receber_baixa", "manejo_recebivel_origem");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_equipamento", "manejo_equipamento_uso");
                await Grant("SELECT, INSERT", app.UserID, "manejo_equipamento_revisao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_documento");
                await Grant("SELECT, INSERT", app.UserID, "manejo_documento_arquivo");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_despesa", "manejo_posicao_caixa");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_fornecedor", "manejo_categoria_financeira");
                await Grant("SELECT, INSERT", app.UserID, "manejo_recorrencia_encerramento");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "manejo_despesa_parcela");
                await Grant("SELECT, INSERT", app.UserID, "manejo_despesa_baixa", "manejo_despesa_arquivo");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manejo_comissao_fechamento");
                await Grant("SELECT, INSERT", app.UserID, "manejo_comissao_item", "manejo_comissao_repasse");
            }
            if (product.Slug == "sst")
            {
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "exame_contato");
                await Grant("SELECT, INSERT", app.UserID, "exame_convocacao");
                await Grant("SELECT", worker.UserID, "exame_contato");
                await Grant("SELECT, UPDATE (`sent`)", worker.UserID, "exame_convocacao");
                await Grant("UPDATE (`status`, `convoked_at`, `version`)", worker.UserID, "exame_ocupacional");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `active`)", worker.UserID, "cadastro_item");
                await Grant("SELECT (`id`, `name`)", worker.UserID, "empresa");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "estabelecimento", "funcao_estabelecimento", "trabalhador_vinculo", "grupo_exposicao", "ambiente_externo");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "terceiro");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "jornada_trabalho");
                await Grant("SELECT, INSERT", app.UserID, "trabalhador_cpf_chave");
                await Grant("SELECT, INSERT, DELETE", app.UserID, "grupo_exposicao_funcao", "grupo_exposicao_trabalhador");
                await Grant("SELECT, INSERT", app.UserID, "ordem_exposicao", "trabalhador_importacao", "trabalhador_transferencia", "trabalhador_transferencia_item", "ghe_importacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "risco_ocupacional", "acao_preventiva", "programa_risco", "matriz_risco");
                await Grant("SELECT, INSERT", app.UserID, "pgr_ocorrencia", "fap_revisao", "beneficio_inss", "beneficio_inss_revisao", "horas_exposicao_revisao");
                await Grant("UPDATE (`revision_id`, `cancellation_reason`)", app.UserID, "pgr_ocorrencia");
                await Grant("SELECT, INSERT", app.UserID, "matriz_risco_revisao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "ergonomia_avaliacao");
                await Grant("SELECT, INSERT", app.UserID, "ergonomia_revisao", "ergonomia_risco", "ergonomia_arquivo");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "psicossocial_questionario", "psicossocial_codigo");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "psicossocial_resposta_texto");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "automacao_smtp");
                await Grant("SELECT, INSERT", app.UserID, "automacao_smtp_teste");
                await Grant("SELECT", worker.UserID, "automacao_smtp");
                await Grant("SELECT, UPDATE", worker.UserID, "automacao_smtp_teste");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "cipa_ciclo", "cipa_inscricao", "cipa_eleitor");
                await Grant("SELECT, INSERT", app.UserID, "cipa_voto", "cipa_historico", "cipa_arquivo");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "atividade_critica", "permissao_trabalho");
                await Grant("SELECT, INSERT", app.UserID, "permissao_trabalho_historico");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "denuncia_canal", "denuncia_responsavel", "denuncia");
                await Grant("SELECT, INSERT", app.UserID, "denuncia_historico", "denuncia_evidencia");
                await Grant("SELECT, INSERT", app.UserID, "evidencia_acao_preventiva", "programa_risco_revisao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "lista_inspecao", "inspecao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "desvio_categoria", "desvio_meta");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "informe_risco");
                await Grant("SELECT, INSERT", app.UserID, "lista_inspecao_revisao", "inspecao_evidencia");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "acidente");
                await Grant("SELECT, INSERT", app.UserID, "acidente_evidencia", "acidente_esocial_rascunho");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "epi_lote", "epi_entrega");
                await Grant("SELECT, INSERT", app.UserID, "epi_movimento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "epi_kit");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "epi_kit_item");
                await Grant("SELECT, INSERT", app.UserID, "epi_kit_entrega");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "epi_compra");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "epi_compra_item");
                await Grant("SELECT, INSERT", app.UserID, "epi_compra_recebimento", "epi_compra_rec_item");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "epi_assinatura");
                await Grant("SELECT", worker.UserID, "epi_assinatura");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "treinamento_grupo", "treinamento_modelo", "treinamento", "treinamento_participante");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "treinamento_portal_curso", "treinamento_portal_matricula", "treinamento_solicitacao_codigo");
                await Grant("SELECT, INSERT", app.UserID, "treinamento_portal_revisao");
                await Grant("SELECT, INSERT", app.UserID, "treinamento_arquivo");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "agenda_atividade", "agenda_obrigacao_ignorada");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "profissional", "contrato_projeto", "treinamento_instrutor");
                await Grant("SELECT, INSERT, DELETE", app.UserID, "instrutor_uf", "instrutor_modelo");
                await Grant("SELECT, INSERT", app.UserID, "contrato_projeto_arquivo", "contrato_negociacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "contrato_competencia", "conta_receber");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "conta_receber_parcela");
                await Grant("SELECT, INSERT", app.UserID, "conta_receber_baixa");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "arquivo_digital");
                await Grant("SELECT, INSERT", app.UserID, "arquivo_digital_revisao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "arquivo_digital_regra");
                await Grant("SELECT, INSERT", app.UserID, "arquivo_digital_regra_aplicada");
                await Grant("UPDATE (`approved`, `reviewer_id`, `reviewer`, `reason`, `decided`)", app.UserID, "arquivo_digital_regra_aplicada");
                await Grant("SELECT, INSERT, DELETE", app.UserID, "arquivo_digital_destinatario");
                await Grant("SELECT, INSERT", app.UserID, "arquivo_digital_email");
                await Grant("SELECT", worker.UserID, "arquivo_digital_destinatario", "arquivo_digital_email");
                await Grant("UPDATE (`sent`, `canceled`)", worker.UserID, "arquivo_digital_email");
                await Grant("SELECT (`account_id`, `email`, `email_verified`)", worker.UserID, "credencial");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `creator_id`, `current_revision`, `active`, `clinical`, `financial`, `cipa_cycle_id`)",
                    worker.UserID, "arquivo_digital");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `owner_id`)", worker.UserID, "cipa_ciclo");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `document_id`, `actor_id`, `number`, `ends_on`)",
                    worker.UserID, "arquivo_digital_revisao");
                await Grant("SELECT (`company_id`, `branch_id`, `revision_id`, `rule_id`, `approved`, `attach_by`, `renew_on`, `warn_on`)",
                    worker.UserID, "arquivo_digital_regra_aplicada");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `active`, `reminder_days`)", worker.UserID, "arquivo_digital_regra");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "laudo_tecnico");
                await Grant("SELECT, INSERT", app.UserID, "laudo_tecnico_revisao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "esocial_empregador");
                await Grant("SELECT, INSERT", app.UserID, "esocial_certificado_conferencia");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "esocial_evento", "esocial_evento_revisao");
                await Grant("SELECT, INSERT", app.UserID, "esocial_evento_consulta");
                await Grant("SELECT", worker.UserID, "esocial_evento", "esocial_evento_consulta", "acidente", "estabelecimento", "laudo_tecnico",
                    "laudo_tecnico_revisao", "ordem_documento", "ordem_evento", "exame_ocupacional");
                await Grant("SELECT, UPDATE", worker.UserID, "esocial_evento_revisao");
                await Grant("UPDATE (`version`)", worker.UserID, "esocial_evento", "unidade");
                await Grant("INSERT", worker.UserID, "auditoria");
                await Grant("SELECT", worker.UserID, "esocial_empregador", "cliente", "cliente_unidade", "unidade",
                    "ordem", "vinculo", "usuario", "autorizacao_clinica", "profissional");
                await Grant("SELECT, UPDATE", worker.UserID, "esocial_certificado_conferencia");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "autorizacao_clinica");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "atendimento_clinico", "exame_ocupacional");
                await Grant("SELECT, INSERT", app.UserID, "exame_valor_revisao");
                await Grant("SELECT, INSERT", app.UserID, "atendimento_clinico_arquivo", "exame_audiometria", "exame_classificacao");
                await Grant("SELECT, INSERT", app.UserID, "atendimento_clinico_cobranca");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "pcmso_programa", "pcmso_cat", "pcmso_acompanhamento", "pcmso_doenca", "pcmso_convocacao_config");
                await Grant("SELECT, INSERT", app.UserID, "pcmso_revisao", "pcmso_exame", "pcmso_relatorio_emitido", "pcmso_empregador_aviso");
                await Grant("SELECT", worker.UserID, "pcmso_convocacao_config", "pcmso_empregador_aviso");
                await Grant("UPDATE (`sent`)", worker.UserID, "pcmso_empregador_aviso");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "atestado");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `worker_id`, `establishment_id`, `recorder_id`, `encounter_id`, `accident_id`, `status`, `counts_as_absence`, `version`, `number`, `worker`, `registration`, `establishment`, `starts_on`, `ends_on`)", worker.UserID, "atestado");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `order_id`, `recorder_id`)", worker.UserID, "atendimento_clinico");
                await Grant("SELECT, INSERT", app.UserID, "atestado_arquivo");
            }
            if (Tonni.Application.SolarPlanPortal.Supports(product.Slug) && product.Slug != "energia-solar")
            {
                await Grant("SELECT", app.UserID, "assinatura_tonni_oferta");
                await Grant("SELECT, INSERT (id, company_id, number, offer_code, offer_version, plan_name, modules, amount, requested_at, due_on, pix_receiver, pix_city, protected_pix_key, version, upgrade_from_id, upgrade_terms, pix_transaction_id), UPDATE (cancelled_at, renewal_cancelled_at, version)", app.UserID, "assinatura_tonni_fatura");
            }
            if (product.Slug == "climatizacao")
            {
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "local_climatizado", "ambiente_climatizado", "modelo_climatizacao", "equipamento_climatizacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "classificacao_modelo");
                await Grant("SELECT, INSERT, DELETE", app.UserID, "modelo_clima_favorito");
                await Grant("SELECT, INSERT", app.UserID, "ordem_equipamento_clima");
                await Grant("SELECT, INSERT", app.UserID, "importacao_ativo");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "contrato_clima", "rotina_clima", "visita_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "visita_conjunta_clima", "visita_conjunta_ordem_clima");
                await Grant("SELECT, INSERT, UPDATE", worker.UserID, "visita_conjunta_clima");
                await Grant("SELECT, INSERT", worker.UserID, "visita_conjunta_ordem_clima");
                await Grant("SELECT, INSERT", app.UserID, "renovacao_contrato_clima");
                await Grant("SELECT", worker.UserID, "renovacao_contrato_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "renovacao_clima_assinatura");
                await Grant("SELECT", worker.UserID, "renovacao_clima_assinatura");
                await Grant("SELECT, INSERT, DELETE", app.UserID, "contrato_clima_equipamento");
                await Grant("SELECT, INSERT", app.UserID, "rotina_clima_execucao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "procedimento_clima");
                await Grant("SELECT, INSERT", app.UserID, "procedimento_clima_revisao", "ordem_procedimento_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "plano_manutencao_clima", "aplicacao_plano_clima");
                await Grant("SELECT, INSERT", app.UserID, "leitura_horimetro_clima");
                await Grant("SELECT", worker.UserID, "leitura_horimetro_clima");
                await Grant("SELECT, INSERT", app.UserID, "plano_manutencao_clima_revisao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "pmoc_local_clima", "pmoc_local_clima_emissao");
                await Grant("SELECT, INSERT, UPDATE (revoked, revocation_reason)", app.UserID, "plano_local_clima_emissao");
                await Grant("SELECT", worker.UserID, "procedimento_clima", "procedimento_clima_revisao");
                await Grant("SELECT, INSERT", worker.UserID, "ordem_procedimento_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "oportunidade_clima", "orcamento_clima", "pagamento_orcamento_clima", "acesso_cliente_clima");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "sessao_cliente_clima");
                await Grant("SELECT, INSERT", app.UserID, "pagamento_orcamento_clima_historico");
                await Grant("SELECT, INSERT", app.UserID, "orcamento_clima_evento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "portal_clima_link", "avaliacao_clima_config", "avaliacao_clima");
                await Grant("SELECT", worker.UserID, "avaliacao_clima_config");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `client_unit_id`, `name`, `email`, `phone`, `active`, `preferred_channel`)", worker.UserID, "cliente_contato");
                await Grant("SELECT, UPDATE", worker.UserID, "avaliacao_clima");
                await Grant("SELECT, INSERT, UPDATE", worker.UserID, "avaliacao_clima_limite");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "atendimento_clima_qr", "atendimento_clima_solicitacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "sensor_clima", "regra_alarme_clima", "alarme_clima", "placa_clima");
                await Grant("SELECT, INSERT", app.UserID, "leitura_sensor_clima");
                await Grant("SELECT", worker.UserID, "regra_alarme_clima");
                await Grant("UPDATE (`version`)", worker.UserID, "sensor_clima");
                await Grant("SELECT, INSERT, UPDATE (`ended`, `end_reason`, `version`)", worker.UserID, "alarme_clima");
                await Grant("SELECT, INSERT", worker.UserID, "abertura_ordem_clima");
                await Grant("SELECT (`company_id`, `branch_id`, `sensor_id`, `active`, `owner_id`, `provisioned_at`, `last_contact_at`)", worker.UserID, "placa_clima");
                await Grant("SELECT (`company_id`, `branch_id`, `sensor_id`, `connection_id`)", worker.UserID, "ponto_sitrad_clima");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `active`, `collector_owner_id`, `last_contact_at`)", worker.UserID, "conexao_sitrad_clima");
                await Grant("SELECT (`company_id`, `use_sensor_automatic_orders`, `alarm_order_options`, `version`)", worker.UserID, "perfil_documental_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "conexao_sitrad_clima", "modelo_acesso_clima");
                await Grant("SELECT, INSERT", app.UserID, "convite_modelo_acesso_clima");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "ponto_sitrad_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "assinatura_monitoramento_clima");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "assinatura_monitoramento_ponto_clima");
                await Grant("SELECT", app.UserID, "assinatura_monitoramento_fatura_clima");
                await Grant("SELECT", worker.UserID, "assinatura_monitoramento_clima", "assinatura_monitoramento_ponto_clima", "sensor_clima");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `client_unit_id`, `place_id`, `revoked_at`, `activated_at`)", worker.UserID, "acesso_cliente_clima");
                await Grant("SELECT, INSERT", worker.UserID, "assinatura_monitoramento_fatura_clima");
                await Grant("UPDATE (`paid_at`, `bank_receipt`, `checked_at`, `review`)", worker.UserID, "assinatura_monitoramento_fatura_clima");
                await Grant("UPDATE (`name`)", worker.UserID, "unidade");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "fiscal_rascunho");
                await Grant("SELECT, INSERT", app.UserID, "fiscal_tentativa");
                await Grant("SELECT", worker.UserID, "empresa", "unidade", "usuario", "vinculo", "cliente", "cliente_unidade", "config_fluxo",
                    "cadastro_item", "local_climatizado", "ambiente_climatizado", "modelo_climatizacao", "equipamento_climatizacao",
                    "contrato_clima", "contrato_clima_equipamento");
                await Grant("SELECT (`company_id`, `version`, `require_attendance_photo`, `require_customer_signature`, `deadline_rules`, `preventive_mode`, `document_contact`, `provider_details`, `order_report_policy`)",
                    worker.UserID, "perfil_documental_clima");
                await Grant("SELECT (`company_id`, `display_name`, `color`, `logo`)", worker.UserID, "aparencia_empresa");
                await Grant("SELECT, UPDATE", worker.UserID, "rotina_clima");
                await Grant("SELECT, INSERT", worker.UserID, "ordem", "ordem_equipamento_clima", "rotina_clima_execucao");
                await Grant("INSERT", worker.UserID, "auditoria", "fila");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "lancamento_clima");
                await Grant("SELECT, INSERT", app.UserID, "fechamento_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "relatorio_periodo_clima", "tecnico_clima", "servico_catalogo_clima");
                await Grant("SELECT, INSERT, DELETE", app.UserID, "relatorio_periodo_ordem_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "fechamento_ordem_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "recorrencia_clima");
                await Grant("SELECT, INSERT", app.UserID, "baixa_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "caixa_conta_clima", "categoria_financeira_clima", "fornecedor_clima", "centro_custo_clima", "perfil_documental_clima");
                await Grant("SELECT, INSERT", worker.UserID, "lancamento_clima");
                await Grant("SELECT, UPDATE (`job_id`)", worker.UserID, "recorrencia_clima");
                await Grant("UPDATE (`billing_job_id`)", worker.UserID, "contrato_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "garantia_clima", "garantia_clima_regra");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "registro_visita_clima");
                await Grant("SELECT, INSERT", app.UserID, "visita_preventiva_clima", "visita_preventiva_ordem_clima");
                await Grant("SELECT, INSERT", app.UserID, "evidencia_visita_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "peca_clima", "pendencia_peca_ordem_clima", "abertura_ordem_clima");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "rascunho_ordem_clima");
                await Grant("SELECT, INSERT", app.UserID, "movimento_peca_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "custo_clima", "tarifa_custo_clima");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "regra_comissao_clima");
            }
            await Grant("SELECT, UPDATE", worker.UserID, "fila");
            await Grant("SELECT, INSERT, UPDATE", app.UserID, "credencial", "sessao", "limite_acesso");
            await Grant("SELECT, INSERT, UPDATE", app.UserID, "preferencia_usuario");
            await Grant("SELECT, INSERT", app.UserID, "aviso_leitura");
            await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "codigo_acesso");
            await Grant("INSERT", app.UserID, "auditoria_acesso", "fila_acesso");
            await Grant("SELECT, UPDATE", worker.UserID, "fila_acesso");
            await Grant("SELECT, DELETE", worker.UserID, "limite_acesso", "codigo_acesso", "sessao");
            if (product.Slug == "energia-solar")
            {
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "unidade_consumidora_solar", "premissa_solar", "oportunidade_solar", "ordem_origem_solar");
                await Grant("SELECT, INSERT", app.UserID, "conta_referencia_solar", "oportunidade_solar_evento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "item_projeto_solar", "fonte_geracao_solar", "dimensionamento_solar", "arranjo_solar", "comparativo_solar");
                await Grant("SELECT, INSERT", app.UserID, "proposta_solar");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "proposta_solar_revisao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "aceite_solar", "projeto_fotovoltaico");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "instalacao_solar_tarefa");
                await Grant("SELECT, INSERT", app.UserID, "instalacao_solar_foto");
                await Grant("SELECT, INSERT", app.UserID, "documento_tecnico_solar");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "revisao_documento_solar");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "homologacao_solar");
                await Grant("SELECT, INSERT", app.UserID, "homologacao_solar_historico");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "entrega_tecnica_solar", "termo_solar_assinatura", "conexao_meta_solar", "contato_meta_solar", "medicao_proposta_solar");
                await Grant("SELECT", worker.UserID, "termo_solar_assinatura");
                await Grant("SELECT (id, company_id, branch_id, order_id, registered_event_id, active, term_code, number)", worker.UserID, "entrega_tecnica_solar");
                await Grant("SELECT (id, company_id, branch_id, order_id, event_id, kind)", worker.UserID, "ordem_documento");
                await Grant("SELECT (id, company_id, branch_id, archived, client_unit_id)", worker.UserID, "ordem");
                await Grant("SELECT (id, company_id, branch_id, active)", worker.UserID, "cliente_unidade");
                await Grant("INSERT", worker.UserID, "auditoria");
                await Grant("SELECT, INSERT", app.UserID, "material_comercial_solar");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "revisao_comercial_solar");
                await ExecuteAsync(server, $"GRANT EXECUTE ON PROCEDURE `{database}`.`{product.TablePrefix}{SolarCompanyPurge.Procedure}` TO {Literal(worker.UserID)}@'localhost'", ct);
                await Grant("SELECT", app.UserID, "plano_solar_oferta");
                await Grant("SELECT (id, company_id, number, plan_name, modules, amount, requested_at, due_on, paid_on, payment_reference, starts_on, ends_before, cancelled_at, renewal_cancelled_at, access_ended_at, upgrade_from_id, upgrade_terms, replaced_at, pix_transaction_id, pix_received_at, pix_review)", worker.UserID, "plano_solar_fatura");
                await Grant("SELECT, INSERT (id, company_id, number, offer_code, offer_version, plan_name, modules, amount, requested_at, due_on, pix_receiver, pix_city, protected_pix_key, version, upgrade_from_id, upgrade_terms, pix_transaction_id), UPDATE (cancelled_at, renewal_cancelled_at, access_ended_at, version)", app.UserID, "plano_solar_fatura");
                await Grant("SELECT (id, code_hash, campaign, modules, redeem_through, max_uses, used_count, active, days), UPDATE (used_count)", app.UserID, "plano_solar_cupom");
                await Grant("SELECT, INSERT (id, company_id, coupon_id, campaign, modules, redeemed_at, ends_before), UPDATE (access_ended_at)", app.UserID, "plano_solar_cupom_empresa");
                await Grant("SELECT (id, company_id, campaign, modules, redeemed_at, ends_before, access_ended_at)", worker.UserID, "plano_solar_cupom_empresa");
                await Grant("SELECT, INSERT", app.UserID, "empresa_exportacao_solar");
                await Grant("SELECT", app.UserID, "empresa_exportacao_solar_parte");
                await Grant("SELECT, UPDATE", worker.UserID, "empresa_exportacao_solar");
                await Grant("SELECT, INSERT, DELETE", worker.UserID, "empresa_exportacao_solar_parte");
                await Grant("SELECT", worker.UserID, "empresa", "cliente", "cliente_contato", "cliente_endereco", "ordem_evento", "unidade_consumidora_solar", "premissa_solar", "conta_referencia_solar", "oportunidade_solar", "oportunidade_solar_evento");
                await Grant("SELECT", worker.UserID, "item_projeto_solar", "fonte_geracao_solar", "dimensionamento_solar", "arranjo_solar", "comparativo_solar", "proposta_solar", "aceite_solar", "projeto_fotovoltaico");
                await Grant("SELECT", worker.UserID, "instalacao_solar_tarefa", "instalacao_solar_foto", "documento_tecnico_solar", "revisao_documento_solar", "homologacao_solar", "homologacao_solar_historico", "material_comercial_solar", "revisao_comercial_solar");
                await Grant("SELECT (id, company_id, branch_id, client_id, address, contact, email, active)", worker.UserID, "cliente_unidade");
                await Grant("SELECT (id, company_id, branch_id, client_unit_id, sequence_number, title, step, assigned_id, created, due, closed, amount, archived)", worker.UserID, "ordem");
                await Grant("SELECT (id, company_id, branch_id, order_id, event_id, revision_id, kind, name, author, issued, content)", worker.UserID, "ordem_documento");
                await Grant("SELECT (id, company_id, branch_id, proposal_id, order_id, number, title, snapshot, valid_until, total, published_at, registered_event_id, accepted_event_id, active)", worker.UserID, "proposta_solar_revisao");
                await Grant("SELECT (id, company_id, branch_id, project_id, order_id, number, term_code, day, responsible, recipient, notes, documents, active, proof_name, proof_media, proof_content)", worker.UserID, "entrega_tecnica_solar");
            }
            if (product.Slug == "locacao")
            {
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "perfil_acervo_locacao", "categoria_acervo", "local_operacional");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "manutencao_acervo", "tarifa_locacao", "orcamento_locacao", "reserva_carteira", "alteracao_contrato_locacao");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "reserva_carteira_item");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "catalogo_publicacao", "catalogo_equipamento", "catalogo_solicitacao", "catalogo_apresentacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "agenda_entrega_locacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "devolucao_unidade_locacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "conta_receber", "regra_encargo_locacao");
                await Grant("SELECT, INSERT", app.UserID, "importacao_csv_locacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "modulo_locacao");
                await Grant("SELECT", worker.UserID, "modulo_locacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "agenda_google_locacao");
                await Grant("SELECT", app.UserID, "agenda_google_evento");
                await Grant("SELECT, UPDATE", worker.UserID, "agenda_google_locacao");
                await Grant("SELECT, INSERT, UPDATE", worker.UserID, "agenda_google_evento");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `booking_id`, `scheduled_at`, `cancelled`, `completed_event_id`)", worker.UserID, "agenda_entrega_locacao");
                await Grant("SELECT", app.UserID, "meu_plano", "meu_plano_fatura", "meu_plano_pagamento");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "relatorio_agendado");
                await Grant("SELECT, INSERT, DELETE", app.UserID, "relatorio_favorito");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "dre_ajuste");
                await Grant("SELECT", worker.UserID, "dre_ajuste");
                await Grant("SELECT", app.UserID, "relatorio_agendado_execucao");
                await Grant("SELECT, UPDATE", worker.UserID, "relatorio_agendado");
                await Grant("SELECT, INSERT, UPDATE", worker.UserID, "relatorio_agendado_execucao");
                await Grant("INSERT", worker.UserID, "fila");
                await Grant("SELECT (`account_id`, `email`, `email_verified`)", worker.UserID, "credencial");
                await Grant("SELECT (`company_id`, `branch_id`, `order_id`, `approved`)", worker.UserID, "ordem_aprovacao");
                await Grant("SELECT", worker.UserID, "cadastro_item", "manutencao_acervo", "reserva", "devolucao_unidade_locacao", "reserva_carteira",
                    "reserva_carteira_item", "orcamento_locacao", "ordem_evento", "conta_receber_parcela", "conta_receber_baixa",
                    "caixa_lancamento", "categoria_financeira", "caixa_conta", "conta_pagar", "conta_pagar_parcela", "conta_pagar_pagamento");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `sequence_number`)", worker.UserID, "compra_locacao");
                await Grant("SELECT (`company_id`, `branch_id`, `purchase_id`, `add_to_acervo`, `received`, `unit_price`)",
                    worker.UserID, "compra_locacao_item");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `category`, `asset_category_id`)", worker.UserID, "perfil_acervo_locacao");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `name`)", worker.UserID, "categoria_acervo");
                await Grant("SELECT (`id`, `company_id`, `branch_id`, `sequence_number`, `month`, `revision`, `closed_at`, `reopened_at`, `author`, `snapshot`)",
                    worker.UserID, "caixa_fechamento");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "conta_receber_parcela");
                await Grant("SELECT, INSERT", app.UserID, "conta_receber_baixa");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "fornecedor_oficina", "conta_pagar", "caixa_lancamento", "caixa_fechamento", "caixa_conta", "categoria_financeira");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "compra_locacao");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "compra_locacao_item");
                await Grant("SELECT, INSERT", app.UserID, "compra_locacao_recebimento", "compra_locacao_acervo");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "documento_locacao", "lembrete_locacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "aviso_diario_locacao");
                await Grant("SELECT, INSERT, UPDATE", worker.UserID, "lembrete_locacao");
                await Grant("SELECT, UPDATE", worker.UserID, "aviso_diario_locacao");
                await Grant("SELECT, INSERT, UPDATE", app.UserID, "encerramento_conta");
                await Grant("SELECT, UPDATE (`completed_at`, `version`)", worker.UserID, "encerramento_conta");
                await Grant("UPDATE (`rental_closed_at`)", worker.UserID, "empresa");
                await Grant("SELECT", worker.UserID, "empresa", "cliente", "cliente_unidade", "cliente_contato", "ordem", "ordem_documento",
                    "conta_receber", "documento_locacao");
                await Grant("INSERT", worker.UserID, "auditoria");
                await Grant("SELECT, INSERT, UPDATE, DELETE", app.UserID, "conta_pagar_parcela");
                await Grant("SELECT, INSERT", app.UserID, "conta_pagar_pagamento");
            }
            if (seed)
            {
                await using var db = Connect(root.ConnectionString, product);
                using var store = Environment.GetEnvironmentVariable("TONNI_SEED_ATTACHMENTS") == "1"
                    ? new S3ObjectStore("http://127.0.0.1:58333", "tonni-" + product.Slug, "tonni-local", "tonni-local-object-storage-only") : null;
                if (store is not null) await store.EnsureBucketAsync(ct);
                await SeedAsync(db, product, store, fixturePath, ct);
            }
            Console.WriteLine($"MySQL pronto · {product.Slug}");
        }
    }

    internal static TonniDb Connect(string connection, Product product) => new(
        (DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(), connection).Options, product);

    private static string LocalServiceAccount(Product product, string role)
        => "tonnicore_" + (product.Slug == "videoconferencia" ? "videoconf_" : product.TablePrefix) + role;

    internal static async Task SchemaAsync(string connection, Product product, CancellationToken ct)
    {
        var security = product.Slug == "seguranca";
        var workshop = product.Slug == "extintores";
        var climate = product.Slug == "climatizacao";
        var sst = product.Slug == "sst";
        var pestControl = product.Slug == "dedetizacao";
        var water = product.Slug == "agua-e-gas";
        var solar = product.Slug == "energia-solar";
        var rental = product.Slug == "locacao";
        var supportOpeningVersion = workshop ? 60 : security ? 40 : climate ? 100 : sst ? 90 : pestControl ? 36 : water ? 40 : solar ? 43 : rental ? 42 : 14;
        var expansion = ExpansionProducts.Includes(product.Slug);
        var currentVersion = expansion ? 15 : sst ? 97 : pestControl ? 37 : rental ? 44 : supportOpeningVersion;
        await using var db = Connect(connection, product);
        await using var server = new MySqlConnection(connection);
        await server.OpenAsync(ct);
        await ExecuteAsync(server, """
            CREATE TABLE IF NOT EXISTS tonni_schema (
                segment VARCHAR(40) PRIMARY KEY, version INT NOT NULL
            ) ENGINE=InnoDB
            """, ct);
        await using var check = new MySqlCommand("SELECT version FROM tonni_schema WHERE segment = @segment", server);
        check.Parameters.AddWithValue("@segment", product.Slug);
        var found = await check.ExecuteScalarAsync(ct);
        if (found is not null && Convert.ToInt32(found) != 0)
        {
            var version = Convert.ToInt32(found);
            if (version == currentVersion) return;
            if (version < 1 || version > currentVersion) throw new InvalidOperationException("Versão de esquema MySQL incompatível.");

            if (version == 1)
                foreach (var suffix in new[] { "ordem", "chamado" }) await AddRecordNumberAsync(db, server, suffix, ct);
            if (version < 3) await CreateTablesAsync(db, server, IdentityModel.Tables, ct);
            if (version < 4)
            {
                await CreateTablesAsync(db, server, ["cadastro_item"], ct);
                await AddManagementColumnsAsync(db, server, ct);
            }
            if (expansion && version < 15)
                await CreateTablesAsync(db, server, ["modulo_registro", "modulo_evento", "modulo_anexo"], ct);
            if (security && version < 5)
                await CreateTablesAsync(db, server, ["local_monitorado", "sistema_instalado"], ct);
            if (security && version < 20)
                await CreateTablesAsync(db, server, ["equipamento_instalado"], ct);
            if (security && version < 5)
                await CreateTablesAsync(db, server, ["ocorrencia", "ocorrencia_acao"], ct);
            if (security && version < 6)
                await CreateTablesAsync(db, server, ["peca", "peca_movimento"], ct);
            if (security && version < 7)
                await CreateTablesAsync(db, server, ["checklist_modelo", "checklist_revisao", "plano_preventivo", "visita_agendada"], ct);
            if (security && version < 17)
            {
                await AddUniqueKeyAsync(db, server, "local_monitorado", "local_monitorado_cliente_unico", "`company_id`, `branch_id`, `client_unit_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["orcamento_tecnico", "orcamento_tecnico_equipamento", "orcamento_tecnico_evento"], ct);
            }
            if (security && version < 18)
                await CreateTablesAsync(db, server, ["contrato_manutencao", "contrato_manutencao_evento", "contrato_manutencao_plano"], ct);
            await CreateTablesAsync(db, server, ["cliente_contato", "cliente_endereco"], ct);
            await CreateTablesAsync(db, server, ["aparencia_empresa"], ct);
            await CreateTablesAsync(db, server, ["modelo_documento", "modelo_revisao"], ct);
            await AddDocumentLinkAsync(db, server, ct);
            await CreateTablesAsync(db, server, ["ordem_aprovacao"], ct);
            await AddColumnAsync(db, server, "ordem_evento", "held", "TINYINT(1) NOT NULL DEFAULT 0", ct);
            await AddDocumentEventScopeAsync(db, server, ct);
            if (workshop && version < 26)
                await CreateTablesAsync(db, server, ["transportadora_oficina", "rota_coleta", "rota_coleta_parada"], ct);
            if (security && version < 19)
                await CreateTablesAsync(db, server, ["conta_receber", "conta_receber_parcela", "conta_receber_baixa", "recebivel_origem"], ct);
            if (security && version < 20)
                await AddSecurityEquipmentLinksAsync(db, server, ct);
            if (security && version < 21)
                await CreateTablesAsync(db, server, ["ocorrencia_reabertura"], ct);
            await CreateTablesAsync(db, server, ["ordem_documento"], ct);
            if (security && version < 22)
            {
                await AddUniqueKeyAsync(db, server, "ordem_documento", "relatorio_visita_documento_uk", "`company_id`, `branch_id`, `order_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["relatorio_visita_config", "relatorio_visita_entrega"], ct);
            }
            if (security && version < 23)
            {
                await AddColumnAsync(db, server, "ordem", "security_kind", "VARCHAR(24) NULL", ct);
                await AddColumnAsync(db, server, "ordem", "security_asset_id", "CHAR(36) NULL", ct);
                await AddUniqueKeyAsync(db, server, "equipamento_instalado", "equipamento_ordem_uk", "`company_id`, `branch_id`, `id`", ct);
                await AddScopedForeignKeyAsync(db, server, "ordem", "ordem_equipamento_seg_fk", "equipamento_instalado", "`security_asset_id`", "`id`", ct);
            }
            if (security && version < 24) await AddColumnAsync(db, server, "checklist_revisao", "definition", "JSON NULL", ct);
            if (security && version < 25)
            {
                await AddColumnAsync(db, server, "ordem", "security_requested_at", "DATETIME(6) NULL", ct);
                await AddColumnAsync(db, server, "ordem", "security_estimated_minutes", "INT NULL", ct);
                await AddColumnAsync(db, server, "ordem", "security_internal_notes", "VARCHAR(2000) NULL", ct);
                await AddColumnAsync(db, server, "visita_agendada", "direct_order", "TINYINT(1) NOT NULL DEFAULT 0", ct);
            }
            if (security && version < 26)
            {
                await AddColumnAsync(db, server, "ordem", "security_content", "JSON NULL", ct);
                await CreateTablesAsync(db, server, ["servico_tecnico"], ct);
            }
            if (security && version < 27) await CreateTablesAsync(db, server, ["ordem_equipamento"], ct);
            if (security && version < 28)
            {
                await AddColumnAsync(db, server, "local_monitorado", "address_details_json", "JSON NULL", ct);
                foreach (var (name, type) in new (string Name, string Type)[]
                {
                    ("manufacturer", "VARCHAR(100) NULL"), ("brand", "VARCHAR(100) NULL"), ("model", "VARCHAR(100) NULL"),
                    ("connected_points", "INT NULL"), ("cctv_technology", "VARCHAR(40) NULL"), ("battery", "VARCHAR(160) NULL"),
                    ("installed_on", "DATE NULL"), ("ownership", "VARCHAR(40) NULL"), ("installation_spot", "VARCHAR(100) NULL"),
                    ("description", "VARCHAR(2000) NULL"), ("field_configuration_version", "INT NULL")
                })
                    await AddColumnAsync(db, server, "equipamento_instalado", name, type, ct);
            }
            if (security && version < 29) await CreateTablesAsync(db, server, ["importacao_clientes"], ct);
            if (security && version < 30)
            {
                await AddColumnAsync(db, server, "cliente", "security_trade_name", "VARCHAR(150) NULL", ct);
                await AddColumnAsync(db, server, "cliente_unidade", "security_phone", "VARCHAR(30) NULL", ct);
                await AddColumnAsync(db, server, "cliente_unidade", "security_whatsapp", "VARCHAR(15) NULL", ct);
                await AddColumnAsync(db, server, "cliente_unidade", "security_notes", "VARCHAR(2000) NULL", ct);
            }
            if (security && version < 31)
                await AddColumnAsync(db, server, "cliente_endereco", "complement", "VARCHAR(100) NULL", ct);
            if (security && version < 32)
                await AddColumnAsync(db, server, "cliente", "security_person_type", "VARCHAR(12) NULL", ct);
            if (security && version < 33)
            {
                await AddColumnAsync(db, server, "vinculo", "security_technician_cpf_protected", "VARCHAR(512) NULL", ct);
                await AddColumnAsync(db, server, "vinculo", "security_technician_cpf_ending", "VARCHAR(4) NULL", ct);
                await AddColumnAsync(db, server, "vinculo", "security_technician_mobile", "VARCHAR(16) NULL", ct);
            }
            if (security && version < 34)
                await AddColumnAsync(db, server, "empresa", "security_company_profile_json", "JSON NULL", ct);
            if (security && version < 35) await AllowUnassignedSecurityVisitsAsync(db, server, ct);
            if (security && version < 36)
                await AddColumnAsync(db, server, "ordem", "security_execution_started_at", "DATETIME(6) NULL", ct);
            if (security && version < 37)
                await CreateTablesAsync(db, server, ["assinatura_condicoes", "assinatura_solicitacao"], ct);
            if (security && version < 38)
            {
                await AddColumnAsync(db, server, "empresa", "security_fleet_enabled", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await CreateTablesAsync(db, server, ["frota_veiculo", "frota_uso", "frota_registro"], ct);
            }
            if (security && version < 39)
            {
                await AddColumnAsync(db, server, "empresa", "security_pmoc_enabled", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await CreateTablesAsync(db, server, ["pmoc_preventiva", "pmoc_preventiva_emissao"], ct);
            }
            await AddColumnAsync(db, server, "vinculo", "version", "INT NOT NULL DEFAULT 1", ct);
            await AddColumnAsync(db, server, "convite", "invited_name", "VARCHAR(150) NULL", ct);
            await AddColumnAsync(db, server, "convite", "message", "VARCHAR(1000) NULL", ct);
            await AddColumnAsync(db, server, "auditoria", "detail", "VARCHAR(500) NULL", ct);
            await AddUniqueKeyAsync(db, server, "convite", "convite_escopo_unico", "`company_id`, `id`", ct);
            await CreateTablesAsync(db, server, ["convite_unidade", "perfil_permissao"], ct);
            await AddColumnAsync(db, server, "sessao", "device", "VARCHAR(80) NULL", ct);
            await CreateTablesAsync(db, server, ["preferencia_usuario", "aviso_leitura"], ct);
            if (sst && version < 74) await CreateTablesAsync(db, server, ["terceiro"], ct);
            if (sst && version < 13)
            {
                await AddUniqueKeyAsync(db, server, "cadastro_item", "cadastro_item_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server,
                    ["estabelecimento", "funcao_estabelecimento", "trabalhador_vinculo", "ambiente_externo", "grupo_exposicao", "grupo_exposicao_funcao",
                        "grupo_exposicao_trabalhador", "ordem_exposicao"], ct);
            }
            if (sst && version < 89) await CreateTablesAsync(db, server, ["matriz_risco", "matriz_risco_revisao"], ct);
            if (sst && version < 14)
                await CreateTablesAsync(db, server, ["profissional", "risco_ocupacional", "ambiente_externo", "programa_risco", "programa_risco_revisao"], ct);
            if (sst && version < 15) await CreateTablesAsync(db, server, ["trabalhador_importacao"], ct);
            if (sst && version < 16)
                await CreateTablesAsync(db, server, ["lista_inspecao", "lista_inspecao_revisao", "desvio_categoria", "inspecao", "inspecao_evidencia"], ct);
            if (sst && version < 17)
            {
                await CreateTablesAsync(db, server, ["acidente", "acidente_evidencia", "acidente_esocial_rascunho"], ct);
                await UpgradeSstActionOriginAsync(db, server, ct);
                await CreateTablesAsync(db, server, ["acao_preventiva", "evidencia_acao_preventiva"], ct);
            }
            if (sst && version < 18)
                await CreateTablesAsync(db, server, ["contrato_projeto", "epi_lote", "epi_kit", "epi_kit_item", "epi_kit_entrega", "epi_entrega", "epi_movimento"], ct);
            if (sst && version < 19)
                await CreateTablesAsync(db, server, ["treinamento_grupo", "treinamento_modelo", "treinamento", "treinamento_participante", "treinamento_arquivo"], ct);
            if (sst && version < 20)
                await CreateTablesAsync(db, server, ["agenda_atividade", "agenda_obrigacao_ignorada"], ct);
            if (sst && version < 21)
                await CreateTablesAsync(db, server, ["profissional", "contrato_projeto", "contrato_projeto_arquivo", "treinamento_instrutor"], ct);
            if (sst && version < 22)
                await CreateTablesAsync(db, server, ["autorizacao_clinica"], ct);
            if (sst && version < 23)
                await CreateTablesAsync(db, server, ["atendimento_clinico", "atendimento_clinico_arquivo"], ct);
            if (sst && version < 24)
                await CreateTablesAsync(db, server, ["exame_ocupacional", "exame_audiometria"], ct);
            if (sst && version < 25)
                await CreateTablesAsync(db, server, ["pcmso_programa", "pcmso_revisao", "pcmso_exame"], ct);
            if (sst && version < 26)
            {
                await AddUniqueKeyAsync(db, server, "acidente", "acidente_trabalhador_escopo",
                    "`company_id`, `branch_id`, `establishment_id`, `worker_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["atestado", "atestado_arquivo"], ct);
            }
            if (sst && version < 28)
            {
                await AddUniqueKeyAsync(db, server, "estabelecimento", "estabelecimento_empregador_unico", "`company_id`, `branch_id`, `client_unit_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["cipa_ciclo", "arquivo_digital", "arquivo_digital_revisao"], ct);
            }
            if (sst && version < 29)
                await CreateTablesAsync(db, server, ["laudo_tecnico", "laudo_tecnico_revisao"], ct);
            if (sst && version < 30)
                await CreateTablesAsync(db, server, ["esocial_empregador", "esocial_certificado_conferencia"], ct);
            if (sst && version < 31)
                await CreateTablesAsync(db, server, ["esocial_evento", "esocial_evento_revisao", "esocial_evento_consulta"], ct);
            if (sst && version < 32)
                await CreateTablesAsync(db, server, ["ergonomia_avaliacao", "ergonomia_revisao", "ergonomia_risco"], ct);
            if (sst && version < 33)
                await CreateTablesAsync(db, server, ["cipa_ciclo", "cipa_inscricao", "cipa_eleitor", "cipa_voto", "cipa_historico", "cipa_arquivo"], ct);
            if (sst && version < 34)
                await CreateTablesAsync(db, server, ["atividade_critica", "permissao_trabalho", "permissao_trabalho_historico"], ct);
            if (sst && version < 35)
                await CreateTablesAsync(db, server, ["denuncia_canal", "denuncia_responsavel", "denuncia", "denuncia_historico", "denuncia_evidencia"], ct);
            if (sst && version < 36)
                await CreateTablesAsync(db, server, ["conta_receber", "conta_receber_parcela", "conta_receber_baixa", "contrato_competencia"], ct);
            if (sst && version < 37)
                await UpgradeSstProjectNegotiationsAsync(db, server, ct);
            if (sst && version < 38)
                await CreateTablesAsync(db, server, ["psicossocial_questionario", "psicossocial_codigo"], ct);
            if (sst && version < 39)
                await CreateTablesAsync(db, server, ["exame_contato", "exame_convocacao"], ct);
            if (sst && version < 40)
                await CreateTablesAsync(db, server, ["exame_classificacao"], ct);
            if (sst && version < 41)
                await CreateTablesAsync(db, server, ["pcmso_cat"], ct);
            if (sst && version < 42)
                await CreateTablesAsync(db, server, ["pcmso_acompanhamento", "pcmso_doenca"], ct);
            if (sst && version < 43)
                await CreateTablesAsync(db, server, ["pcmso_relatorio_emitido"], ct);
            if (sst && version < 44)
            {
                await CreateTablesAsync(db, server, ["epi_kit", "epi_kit_item", "epi_kit_entrega"], ct);
                await AddColumnAsync(db, server, "epi_entrega", "kit_issue_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "epi_entrega", "epi_entrega_kit_fk", "epi_kit_entrega",
                    "`worker_id`, `kit_issue_id`", "`worker_id`, `id`", ct);
            }
            if (sst && version < 45)
            {
                await AddUniqueKeyAsync(db, server, "epi_movimento", "epi_movimento_escopo", "`company_id`, `branch_id`, `lot_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["epi_compra", "epi_compra_item", "epi_compra_recebimento", "epi_compra_rec_item"], ct);
            }
            if (sst && version < 46)
                await CreateTablesAsync(db, server, ["epi_assinatura"], ct);
            if (sst && version < 47)
            {
                await AddUniqueKeyAsync(db, server, "arquivo_digital_revisao", "arquivo_digital_revisao_escopo_unico",
                    "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["arquivo_digital_regra", "arquivo_digital_regra_aplicada"], ct);
            }
            if (sst && version < 48)
                await CreateTablesAsync(db, server, ["arquivo_digital_destinatario", "arquivo_digital_email"], ct);
            if (sst && version < 49)
            {
                const string table = "arquivo_digital";
                await AddColumnAsync(db, server, table, "cipa_cycle_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, table, "arquivo_cipa_fk", "cipa_ciclo",
                    "`establishment_id`, `cipa_cycle_id`", "`establishment_id`, `id`", ct);
                await EnsureConstraintAsync(server, db.Table(table), db.Table("arquivo_cipa_ck"),
                    "CHECK (cipa_cycle_id IS NULL OR (establishment_id IS NOT NULL AND worker_id IS NULL))", ct);
            }
            if (sst && version < 50)
            {
                await CreateTablesAsync(db, server, ["desvio_categoria", "desvio_meta"], ct);
                await AddColumnAsync(db, server, "inspecao", "deviation_category_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "inspecao", "observed_employment", "VARCHAR(20) NULL", ct);
                await AddColumnAsync(db, server, "inspecao", "observed_contractor_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "inspecao", "inspecao_categoria_desvio_fk", "desvio_categoria",
                    "`deviation_category_id`", "`id`", ct);
                await AddScopedForeignKeyAsync(db, server, "inspecao", "inspecao_terceira_fk", "cliente_unidade",
                    "`observed_contractor_id`", "`id`", ct);
            }
            if (sst && version < 51)
            {
                await AddUniqueKeyAsync(db, server, "risco_ocupacional", "risco_informe_estabelecimento_uk",
                    "`company_id`, `branch_id`, `establishment_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["informe_risco"], ct);
            }
            if (sst && version < 52)
            {
                await AddColumnAsync(db, server, "laudo_tecnico", "include_company_logo", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, "laudo_tecnico", "cover_name", "VARCHAR(160) NULL", ct);
                await AddColumnAsync(db, server, "laudo_tecnico", "cover_jpeg", "MEDIUMBLOB NULL", ct);
                await AddColumnAsync(db, server, "laudo_tecnico", "cover_width", "INT NULL", ct);
                await AddColumnAsync(db, server, "laudo_tecnico", "cover_height", "INT NULL", ct);
                await AddColumnAsync(db, server, "laudo_tecnico_revisao", "published_word", "MEDIUMBLOB NULL", ct);
            }
            if (sst && version < 53)
            {
                const string program = "programa_risco";
                await AddColumnAsync(db, server, program, "template_revision_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, program, "professional_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, program, "legal_representative", "VARCHAR(150) NULL", ct);
                await AddColumnAsync(db, server, program, "reference_day", "DATE NULL", ct);
                await AddColumnAsync(db, server, program, "include_worker_count", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, program, "psychosocial_external", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, program, "warn_uncovered_risks", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, program, "environment_color", "VARCHAR(7) NULL", ct);
                await AddColumnAsync(db, server, program, "action_color", "VARCHAR(7) NULL", ct);
                await AddColumnAsync(db, server, program, "include_company_logo", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, program, "cover_name", "VARCHAR(160) NULL", ct);
                await AddColumnAsync(db, server, program, "cover_jpeg", "MEDIUMBLOB NULL", ct);
                await AddColumnAsync(db, server, program, "cover_width", "INT NULL", ct);
                await AddColumnAsync(db, server, program, "cover_height", "INT NULL", ct);
                await AddColumnAsync(db, server, "programa_risco_revisao", "word_content", "MEDIUMBLOB NULL", ct);
                await EnsureConstraintAsync(server, db.Table(program), db.Table("pgr_modelo_fk"),
                    $"FOREIGN KEY (`company_id`, `template_revision_id`) REFERENCES `{db.Table("modelo_revisao")}` (`company_id`, `id`)", ct);
                await AddScopedForeignKeyAsync(db, server, program, "pgr_profissional_fk", "profissional",
                    "`professional_id`", "`id`", ct);
            }
            if (sst && version < 54)
            {
                const string program = "pcmso_programa";
                await AddColumnAsync(db, server, program, "group_color", "VARCHAR(7) NULL", ct);
                await AddColumnAsync(db, server, program, "exam_color", "VARCHAR(7) NULL", ct);
                await AddColumnAsync(db, server, program, "cover_name", "VARCHAR(160) NULL", ct);
                await AddColumnAsync(db, server, program, "cover_jpeg", "MEDIUMBLOB NULL", ct);
                await AddColumnAsync(db, server, program, "cover_width", "INT NULL", ct);
                await AddColumnAsync(db, server, program, "cover_height", "INT NULL", ct);
                await AddColumnAsync(db, server, "pcmso_revisao", "word_content", "MEDIUMBLOB NULL", ct);
                await AddColumnAsync(db, server, "pcmso_revisao", "source_fingerprint", "VARCHAR(64) NULL", ct);
            }
            if (sst && version < 55)
            {
                await AddColumnAsync(db, server, "ergonomia_avaliacao", "environment_color", "VARCHAR(7) NULL", ct);
                await AddColumnAsync(db, server, "ergonomia_avaliacao", "cover_name", "VARCHAR(160) NULL", ct);
                await AddColumnAsync(db, server, "ergonomia_avaliacao", "cover_jpeg", "MEDIUMBLOB NULL", ct);
                await AddColumnAsync(db, server, "ergonomia_avaliacao", "cover_width", "INT NULL", ct);
                await AddColumnAsync(db, server, "ergonomia_avaliacao", "cover_height", "INT NULL", ct);
                await AddColumnAsync(db, server, "ergonomia_revisao", "fingerprint", "VARCHAR(64) NULL", ct);
                await AddColumnAsync(db, server, "ergonomia_revisao", "pdf_content", "MEDIUMBLOB NULL", ct);
                await AddColumnAsync(db, server, "ergonomia_revisao", "word_content", "MEDIUMBLOB NULL", ct);
                await AddUniqueKeyAsync(db, server, "ergonomia_revisao", "ergonomia_revisao_escopo_uk", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["ergonomia_arquivo"], ct);
            }
            if (sst && version < 56)
            {
                const string survey = "psicossocial_questionario";
                await AddColumnAsync(db, server, survey, "weights", "JSON NULL", ct);
                await AddColumnAsync(db, server, survey, "opened_at", "DATETIME(6) NULL", ct);
                await AddColumnAsync(db, server, survey, "ended_at", "DATETIME(6) NULL", ct);
                await ExecuteAsync(server, $"""
                    UPDATE `{db.Table(survey)}` survey
                    JOIN (
                        SELECT company_id, branch_id, entity_id,
                            MIN(CASE WHEN action = 'sst.psicossocial_publicar' THEN created END) opened,
                            MIN(CASE WHEN action = 'sst.psicossocial_encerrar' THEN created END) closed,
                            MIN(CASE WHEN action = 'sst.psicossocial_cancelar' THEN created END) canceled
                        FROM `{db.Table("auditoria")}`
                        WHERE result = 'permitido' AND action IN ('sst.psicossocial_publicar', 'sst.psicossocial_encerrar', 'sst.psicossocial_cancelar')
                        GROUP BY company_id, branch_id, entity_id
                    ) history ON history.company_id = survey.company_id AND history.branch_id = survey.branch_id AND history.entity_id = survey.id
                    SET survey.opened_at = COALESCE(survey.opened_at, history.opened),
                        survey.ended_at = COALESCE(survey.ended_at, CASE survey.status WHEN 'Encerrado' THEN history.closed WHEN 'Cancelado' THEN history.canceled END)
                    """, ct);
            }
            if (sst && version < 57)
            {
                await AddColumnAsync(db, server, "trabalhador_vinculo", "cpf_hash", "CHAR(64) CHARACTER SET ascii COLLATE ascii_bin NULL", ct);
                await AddIndexAsync(db, server, "trabalhador_vinculo", "trabalhador_cpf_idx", "`company_id`, `branch_id`, `cpf_hash`", ct, unique: false);
                await CreateTablesAsync(db, server, ["trabalhador_cpf_chave"], ct);
            }
            if (sst && version < 58)
                await CreateTablesAsync(db, server, ["pcmso_convocacao_config"], ct);
            if (sst && version < 59)
                await CreateTablesAsync(db, server, ["exame_valor_revisao"], ct);
            if (sst && version < 60)
                await CreateTablesAsync(db, server, ["treinamento_portal_curso", "treinamento_portal_revisao", "treinamento_portal_matricula"], ct);
            if (sst && version < 61)
            {
                await AddColumnAsync(db, server, "laudo_tecnico", "ppp_classification", "VARCHAR(45) NULL", ct);
                await AddColumnAsync(db, server, "laudo_tecnico", "ppp_shift_rotation", "VARCHAR(150) NULL", ct);
            }
            if (sst && version < 62)
            {
                await AddColumnAsync(db, server, "atendimento_clinico", "labels", "VARCHAR(250) NOT NULL DEFAULT ''", ct);
                await CreateTablesAsync(db, server, ["atendimento_clinico_cobranca"], ct);
            }
            if (sst && version < 63)
                await AddColumnAsync(db, server, "psicossocial_questionario", "question_rules", "JSON NULL", ct);
            if (sst && version < 64)
                await CreateTablesAsync(db, server, ["psicossocial_resposta_texto"], ct);
            if (sst && version < 65)
                await CreateTablesAsync(db, server, ["automacao_smtp", "automacao_smtp_teste"], ct);
            if (sst && version < 66)
            {
                await AddColumnAsync(db, server, "cliente_contato", "contact_type", "VARCHAR(12) NULL", ct);
                await AddColumnAsync(db, server, "cliente_contato", "tags", "VARCHAR(300) NULL", ct);
                await AddColumnAsync(db, server, "cliente_contato", "favorite", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, "cliente_contato", "registered_at", "DATETIME(6) NULL", ct);
                await using var restoreContactDates = new MySqlCommand($"""
                    UPDATE `{db.Table("cliente_contato")}` contact
                    JOIN (SELECT company_id, branch_id, entity_id, MIN(created) AS entered
                            FROM `{db.Table("auditoria")}` WHERE action = 'cliente.contato_criar'
                            GROUP BY company_id, branch_id, entity_id) history
                      ON history.company_id = contact.company_id AND history.branch_id = contact.branch_id AND history.entity_id = contact.id
                    SET contact.registered_at = history.entered WHERE contact.registered_at IS NULL
                    """, server);
                await restoreContactDates.ExecuteNonQueryAsync(ct);
            }
            if (sst && version < 67)
            {
                await AddColumnAsync(db, server, "cliente_unidade", "employer_group", "VARCHAR(100) NULL", ct);
                await CreateTablesAsync(db, server, ["ambiente_externo"], ct);
                await AddColumnAsync(db, server, "grupo_exposicao", "external_environment_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "grupo_exposicao", "ghe_ambiente_externo_fk", "ambiente_externo",
                    "`establishment_id`, `external_environment_id`", "`establishment_id`, `id`", ct);
            }
            if (sst && version < 68) await UpgradeSstProgramScopeAsync(db, server, ct);
            if (sst && version < 69) await AddColumnAsync(db, server, "estabelecimento", "inspection_report_emails",
                $"VARCHAR({SstEstablishment.InspectionReportEmailsLimit}) NULL", ct);
            if (sst && version < 70) await CreateTablesAsync(db, server, ["trabalhador_transferencia", "trabalhador_transferencia_item"], ct);
            if (sst && version < 71) await UpgradeSstPpeTermAsync(db, server, ct);
            if (sst && version < 72) await AddColumnAsync(db, server, "trabalhador_vinculo", "supervisor", "TINYINT(1) NOT NULL DEFAULT 0", ct);
            if (sst && version < 73)
            {
                await AddColumnAsync(db, server, "estabelecimento", "state_code", "CHAR(2) NULL", ct);
                await CreateTablesAsync(db, server, ["instrutor_uf", "instrutor_modelo"], ct);
            }
            if (sst && version < 75)
            {
                await AddUniqueKeyAsync(db, server, "terceiro", "terceiro_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await AddColumnAsync(db, server, "trabalhador_vinculo", "third_party_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "trabalhador_vinculo", "trabalhador_terceiro_fk", "terceiro", "`third_party_id`", "`id`", ct);
                await AddColumnAsync(db, server, "trabalhador_transferencia_item", "third_party_name", "VARCHAR(150) NULL", ct);
                await AddColumnAsync(db, server, "epi_entrega", "third_party_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "epi_entrega", "third_party_name", "VARCHAR(150) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "epi_entrega", "epi_entrega_terceiro_fk", "terceiro", "`third_party_id`", "`id`", ct);
            }
            if (sst && version < 76)
            {
                const string table = "arquivo_digital";
                await AddUniqueKeyAsync(db, server, "terceiro", "terceiro_empregador_escopo_unico", "`company_id`, `branch_id`, `client_unit_id`, `id`", ct);
                await AddColumnAsync(db, server, table, "third_party_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, table, "arquivo_terceiro_fk", "terceiro",
                    "`client_unit_id`, `third_party_id`", "`client_unit_id`, `id`", ct);
                await EnsureConstraintAsync(server, db.Table(table), db.Table("arquivo_terceiro_ck"),
                    "CHECK (third_party_id IS NULL OR (establishment_id IS NULL AND worker_id IS NULL AND cipa_cycle_id IS NULL))", ct);
            }
            if (sst && version < 77)
            {
                foreach (var table in new[] { "vinculo", "convite" })
                {
                    await AddColumnAsync(db, server, table, "third_party_id", "CHAR(36) NULL", ct);
                    await AddScopedForeignKeyAsync(db, server, table, table + "_terceiro_fk", "terceiro", "`third_party_id`", "`id`", ct);
                }
                const string workers = "trabalhador_vinculo";
                await AddColumnAsync(db, server, workers, "third_party_author_id", "CHAR(36) NULL", ct);
                await EnsureConstraintAsync(server, db.Table(workers), db.Table("trabalhador_terceiro_autor_fk"),
                    $"FOREIGN KEY (`third_party_author_id`) REFERENCES `{db.Table("usuario")}` (`id`)", ct);
            }
            if (sst && version < 78)
            {
                await AddColumnAsync(db, server, "grupo_exposicao", "additional_environments", "VARCHAR(1500) NULL", ct);
                await CreateTablesAsync(db, server, ["ghe_importacao"], ct);
            }
            if (sst && version < 79)
            {
                await AddColumnAsync(db, server, "acidente", "accident_type", "VARCHAR(30) NULL", ct);
                await AddColumnAsync(db, server, "acidente", "last_changed_at", "DATETIME(6) NULL", ct);
                await AddUniqueKeyAsync(db, server, "acidente", "acidente_trabalhador_escopo",
                    "`company_id`, `branch_id`, `establishment_id`, `worker_id`, `id`", ct);
                await AddColumnAsync(db, server, "atestado", "accident_id", "CHAR(36) NULL", ct);
                await AddIndexAsync(db, server, "atestado", "atestado_acidente_consulta", "`company_id`, `branch_id`, `accident_id`", ct, unique: false);
                await AddScopedForeignKeyAsync(db, server, "atestado", "atestado_acidente_fk", "acidente",
                    "`establishment_id`, `worker_id`, `accident_id`", "`establishment_id`, `worker_id`, `id`", ct);
                await ExecuteAsync(server, $"""
                    UPDATE `{db.Table("acidente")}` accident
                    JOIN (
                        SELECT company_id, branch_id, entity_id, MAX(created) last_change
                        FROM `{db.Table("auditoria")}`
                        WHERE result = 'permitido' AND action IN
                            ('sst.acidente_registrar', 'sst.acidente_editar', 'sst.acidente_concluir', 'sst.acidente_arquivar', 'sst.acidente_restaurar')
                        GROUP BY company_id, branch_id, entity_id
                    ) history ON history.company_id = accident.company_id AND history.branch_id = accident.branch_id AND history.entity_id = accident.id
                    SET accident.last_changed_at = history.last_change
                    WHERE accident.last_changed_at IS NULL
                    """, ct);
            }
            if (sst && version < 80)
            {
                const string events = "esocial_evento";
                await AddColumnAsync(db, server, events, "absence_start_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, events, "absence_end_on", "DATE NULL", ct);
                await AddColumnAsync(db, server, events, "is_absence_end", "TINYINT(1) GENERATED ALWAYS AS ((`absence_start_id` IS NOT NULL)) STORED", ct);
                await AddUniqueKeyAsync(db, server, events, "esocial_origem_etapa_unica",
                    "`company_id`, `branch_id`, `kind`, `source_id`, `environment`, `is_absence_end`", ct);
                await AddScopedForeignKeyAsync(db, server, events, "esocial_termino_inicio_fk", events, "`absence_start_id`", "`id`", ct);
                await EnsureConstraintAsync(server, db.Table(events), db.Table("esocial_termino_check"),
                    "CHECK ((`absence_start_id` IS NULL AND `absence_end_on` IS NULL) OR (`kind` = 'S-2230' AND `absence_start_id` IS NOT NULL AND `absence_end_on` IS NOT NULL))", ct);
                const string original = "IX_sst_esocial_evento_company_id_branch_id_kind_source_id_envir~";
                await using var index = new MySqlCommand("""
                    SELECT COUNT(*) FROM information_schema.STATISTICS
                    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND INDEX_NAME = @name
                    """, server);
                index.Parameters.AddWithValue("@table", db.Table(events));
                index.Parameters.AddWithValue("@name", original);
                if (Convert.ToInt32(await index.ExecuteScalarAsync(ct)) > 0)
                    await ExecuteAsync(server, $"ALTER TABLE `{db.Table(events)}` DROP INDEX `{original}`", ct);
            }
            if (sst && version < 81) await CreateTablesAsync(db, server, ["jornada_trabalho"], ct);
            if (sst && version < 82) await AddColumnAsync(db, server, "atestado", "occupational_snapshot", "JSON NULL", ct);
            if (sst && version < 83) await CreateTablesAsync(db, server, ["treinamento_solicitacao_codigo"], ct);
            if (sst && version < 84)
            {
                await AddColumnAsync(db, server, "trabalhador_vinculo", "protected_birth_date", "VARCHAR(512) NULL", ct);
                await AddColumnAsync(db, server, "pcmso_convocacao_config", "notify_employer", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, "pcmso_convocacao_config", "protected_employer_email", "VARCHAR(900) NULL", ct);
                await CreateTablesAsync(db, server, ["pcmso_empregador_aviso"], ct);
            }
            if (sst && version < 85)
            {
                await AddColumnAsync(db, server, "epi_lote", "is_ppe", "TINYINT(1) NOT NULL DEFAULT 1", ct);
                await AddColumnAsync(db, server, "epi_entrega", "is_ppe", "TINYINT(1) NOT NULL DEFAULT 1", ct);
            }
            if (sst && version < 86)
            {
                await AddColumnAsync(db, server, "epi_entrega", "project_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "epi_entrega", "project_label", "VARCHAR(175) NULL", ct);
                await AddColumnAsync(db, server, "epi_kit_entrega", "project_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "epi_entrega", "epi_entrega_projeto_fk", "contrato_projeto", "`project_id`", "`id`", ct);
                await AddScopedForeignKeyAsync(db, server, "epi_kit_entrega", "epi_kit_projeto_fk", "contrato_projeto", "`project_id`", "`id`", ct);
            }
            if (sst && version < 87)
                await AddColumnAsync(db, server, "risco_ocupacional", "monitoring", "VARCHAR(15) NULL", ct);
            if (sst && version < 88)
                await AddColumnAsync(db, server, "risco_ocupacional", "risk_priority", "TINYINT UNSIGNED NULL", ct);
            if (sst && version < 89)
            {
                await AddColumnAsync(db, server, "risco_ocupacional", "matrix_revision_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "risco_ocupacional", "matrix_band", "TINYINT UNSIGNED NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "risco_ocupacional", "risco_matriz_revisao_fk", "matriz_risco_revisao", "`matrix_revision_id`", "`id`", ct);
            }
            if (sst && version < 91)
                await AddColumnAsync(db, server, "trabalhador_vinculo", "biometric_status", "VARCHAR(15) NULL", ct);
            if (sst && version < 92)
                await AddColumnAsync(db, server, "laudo_tecnico", "group_color", "VARCHAR(7) NULL", ct);
            if (sst && version < 93)
            {
                await AddColumnAsync(db, server, "programa_risco", "risk_assessment_on", "DATE NULL", ct);
                await AddColumnAsync(db, server, "programa_risco", "management_certificate_until", "DATE NULL", ct);
                await AddColumnAsync(db, server, "programa_risco_revisao", "risk_assessment_on", "DATE NULL", ct);
                await AddColumnAsync(db, server, "programa_risco_revisao", "risk_review_due_on", "DATE NULL", ct);
            }
            if (sst && version < 94)
            {
                await AddUniqueKeyAsync(db, server, "programa_risco_revisao", "pgr_rev_escopo_uk",
                    "`company_id`, `branch_id`, `program_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["pgr_ocorrencia"], ct);
            }
            if (sst && version < 95) await CreateTablesAsync(db, server, ["fap_revisao"], ct);
            if (sst && version < 96) await CreateTablesAsync(db, server, ["beneficio_inss", "beneficio_inss_revisao"], ct);
            if (sst && version < 97) await CreateTablesAsync(db, server, ["horas_exposicao_revisao"], ct);
            if (pestControl && version < 24)
            {
                await AddColumnAsync(db, server, "cliente_endereco", "pest_type", "VARCHAR(30) NULL", ct);
                await AddUniqueKeyAsync(db, server, "cliente_endereco", "endereco_local_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["manejo_local_revisao"], ct);
            }
            if (pestControl && version < 13)
                await CreateTablesAsync(db, server, ["manejo_cadastro", "manejo_inspecao"], ct);
            if (pestControl && version < 14)
            {
                await AddUniqueKeyAsync(db, server, "cadastro_item", "cadastro_item_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await AddColumnAsync(db, server, "ordem", "uses_pest_stock", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await CreateTablesAsync(db, server, ["manejo_lote", "manejo_movimento", "manejo_lote_arquivo"], ct);
            }
            if (pestControl && version < 15)
                await CreateTablesAsync(db, server, ["manejo_visita"], ct);
            if (pestControl && version < 16)
                await CreateTablesAsync(db, server, ["manejo_recurso", "manejo_recurso_membro", "manejo_roteiro", "manejo_roteiro_parada"], ct);
            if (pestControl && version < 17)
                await CreateTablesAsync(db, server, ["manejo_oportunidade", "manejo_orcamento"], ct);
            if (pestControl && version < 18)
                await CreateTablesAsync(db, server, ["conta_receber", "conta_receber_parcela", "conta_receber_baixa", "manejo_recebivel_origem"], ct);
            if (pestControl && version < 19)
                await CreateTablesAsync(db, server, ["manejo_equipamento", "manejo_equipamento_revisao", "manejo_equipamento_uso"], ct);
            if (pestControl && version < 20)
            {
                await AddUniqueKeyAsync(db, server, "manejo_inspecao", "manejo_inspecao_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["manejo_documento", "manejo_documento_arquivo"], ct);
            }
            if (pestControl && version < 37)
                await CreateTablesAsync(db, server, ["manejo_fornecedor", "manejo_categoria_financeira"], ct);
            if (pestControl && version < 21)
                await CreateTablesAsync(db, server, ["manejo_despesa", "manejo_despesa_parcela", "manejo_despesa_baixa", "manejo_despesa_arquivo",
                    "manejo_comissao_fechamento", "manejo_comissao_item", "manejo_comissao_repasse"], ct);
            if (pestControl && version < 23)
                foreach (var table in new[] { "manejo_oportunidade", "manejo_orcamento" })
                {
                    await AddColumnAsync(db, server, table, "seller_id", "CHAR(36) NULL", ct);
                    await AddColumnAsync(db, server, table, "seller_name", "VARCHAR(180) NULL", ct);
                }
            if (pestControl && version < 24)
                foreach (var table in new[] { "manejo_oportunidade", "manejo_orcamento", "manejo_visita", "manejo_inspecao" })
                {
                    await AddColumnAsync(db, server, table, "place_id", "CHAR(36) NULL", ct);
                    await AddScopedForeignKeyAsync(db, server, table, table + "_local_fk", "manejo_local_revisao", "`client_unit_id`, `place_id`", "`client_unit_id`, `id`", ct);
                }
            if (pestControl && version < 25)
            {
                await AddColumnAsync(db, server, "cliente_unidade", "pest_registered_at", "DATETIME(6) NULL", ct);
                await ExecuteAsync(server, $"""
                    UPDATE `{db.Prefix}cliente_unidade` AS unidade
                    JOIN (
                        SELECT company_id, branch_id, entity_id,
                            MIN(CASE WHEN action = 'cliente.salvar' THEN created END) AS first_save,
                            COUNT(*) AS changes
                        FROM `{db.Prefix}auditoria`
                        WHERE action IN ('cliente.salvar', 'cliente.editar', 'cliente.arquivar', 'cliente.restaurar')
                            AND result = 'permitido'
                        GROUP BY company_id, branch_id, entity_id
                    ) AS saving ON saving.company_id = unidade.company_id AND saving.branch_id = unidade.branch_id
                        AND saving.entity_id = unidade.client_id
                    SET unidade.pest_registered_at = saving.first_save
                    WHERE unidade.pest_registered_at IS NULL AND saving.first_save IS NOT NULL AND saving.changes = unidade.version
                    """, ct);
            }
            if (pestControl && version < 26)
            {
                await AddColumnAsync(db, server, "manejo_oportunidade", "phone", "VARCHAR(35) NULL", ct);
                await CreateTablesAsync(db, server, ["manejo_conversa"], ct);
            }
            if (pestControl && version < 27)
            {
                await AddUniqueKeyAsync(db, server, "manejo_movimento", "dedet_movimento_lote_escopo", "`company_id`, `branch_id`, `lot_id`, `id`", ct);
                await AddColumnAsync(db, server, "manejo_visita", "treated_area", "DECIMAL(13,2) NULL", ct);
                await CreateTablesAsync(db, server, ["manejo_compra_produto", "manejo_servico_custo"], ct);
            }
            if (pestControl && version < 28)
            {
                await CreateTablesAsync(db, server, ["manejo_despesa_parcela"], ct);
                await AddColumnAsync(db, server, "manejo_despesa_baixa", "part_number", "INT NOT NULL DEFAULT 1", ct);
                await ExecuteAsync(server, $"""
                    INSERT INTO `{db.Table("manejo_despesa_parcela")}`
                        (company_id, branch_id, expense_id, number, due_on, amount, paid)
                    SELECT d.company_id, d.branch_id, d.id, 1, d.due_on, d.amount, d.paid
                    FROM `{db.Table("manejo_despesa")}` AS d
                    WHERE NOT EXISTS (
                        SELECT 1 FROM `{db.Table("manejo_despesa_parcela")}` AS p
                        WHERE p.company_id = d.company_id AND p.branch_id = d.branch_id AND p.expense_id = d.id
                    )
                    """, ct);
                await AddScopedForeignKeyAsync(db, server, "manejo_despesa_baixa", "manejo_despesa_parcela_baixa_fk",
                    "manejo_despesa_parcela", "`expense_id`, `part_number`", "`expense_id`, `number`", ct);
            }
            if (pestControl && version < 29)
            {
                const string expense = "manejo_despesa";
                const string payment = "manejo_despesa_baixa";
                await CreateTablesAsync(db, server, ["manejo_comissao_fechamento", "manejo_comissao_item", "manejo_comissao_repasse"], ct);
                await AddColumnAsync(db, server, expense, "commission_month", "DATE NULL", ct);
                await AddColumnAsync(db, server, expense, "commission_category", "VARCHAR(20) NULL", ct);
                await AddColumnAsync(db, server, expense, "commission_person_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, expense, "commission_closing_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, payment, "commission_payout_id", "CHAR(36) NULL", ct);
                await AddIndexAsync(db, server, expense, "manejo_comissao_periodo_idx", "`company_id`, `branch_id`, `kind`, `commission_month`", ct, unique: false);
                await EnsureConstraintAsync(server, db.Table(expense), db.Table("manejo_comissao_pessoa_fk"),
                    $"FOREIGN KEY (`commission_person_id`) REFERENCES `{db.Table("usuario")}` (`id`)", ct);
                await AddScopedForeignKeyAsync(db, server, expense, "manejo_comissao_despesa_fk", "manejo_comissao_fechamento", "`commission_closing_id`", "`id`", ct);
                await AddScopedForeignKeyAsync(db, server, payment, "manejo_comissao_baixa_fk", "manejo_comissao_repasse", "`commission_payout_id`", "`id`", ct);
            }
            if (climate && version < 59)
                await CreateTablesAsync(db, server, ["categoria_financeira_clima"], ct);
            if (climate && version < 60)
                await CreateTablesAsync(db, server, ["fornecedor_clima"], ct);
            if (climate && version < 61)
                await CreateTablesAsync(db, server, ["centro_custo_clima"], ct);
            if (climate && version < 62)
                await CreateTablesAsync(db, server, ["perfil_documental_clima"], ct);
            if (climate && version < 24)
                await CreateTablesAsync(db, server, ["procedimento_clima", "procedimento_clima_revisao", "ordem_procedimento_clima"], ct);
            if (climate && version < 23)
                await CreateTablesAsync(db, server, ["importacao_ativo"], ct);
            if (climate && version < 21)
            {
                await AddUniqueKeyAsync(db, server, "cadastro_item", "cadastro_item_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["local_climatizado", "ambiente_climatizado", "classificacao_modelo", "modelo_climatizacao",
                    "equipamento_climatizacao", "ordem_equipamento_clima"], ct);
                await CreateTablesAsync(db, server, ["contrato_clima", "renovacao_contrato_clima", "contrato_clima_equipamento",
                    "plano_manutencao_clima", "plano_manutencao_clima_revisao", "aplicacao_plano_clima", "rotina_clima", "rotina_clima_execucao"], ct);
                await CreateTablesAsync(db, server, ["visita_clima"], ct);
                await AddColumnAsync(db, server, "rotina_clima", "automation_owner_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "rotina_clima", "automation_job_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "rotina_clima_execucao", "automatic", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, "contrato_clima", "billing_day", "INT NULL", ct);
                await AddColumnAsync(db, server, "contrato_clima", "billing_owner_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "contrato_clima", "billing_job_id", "CHAR(36) NULL", ct);
                await CreateTablesAsync(db, server, ["regra_comissao_clima", "custo_clima", "tarifa_custo_clima", "recorrencia_clima", "lancamento_clima", "caixa_conta_clima", "baixa_clima"], ct);
                if (version < 18) await CreateTablesAsync(db, server, ["garantia_clima"], ct);
                if (version < 19) await CreateTablesAsync(db, server, ["registro_visita_clima", "evidencia_visita_clima"], ct);
                if (version < 20) await CreateTablesAsync(db, server, ["peca_clima", "movimento_peca_clima"], ct);
            }
            if (climate && version < 24)
            {
                await AddColumnAsync(db, server, "rotina_clima", "procedure_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "rotina_clima", "rotina_procedimento_fk", "procedimento_clima", "`procedure_id`", "`id`", ct);
            }
            if (climate && version < 25)
                await CreateTablesAsync(db, server, ["oportunidade_clima", "orcamento_clima", "orcamento_clima_evento"], ct);
            if (climate && version < 31)
                await AddUniqueKeyAsync(db, server, "garantia_clima", "garantia_clima_escopo", "`company_id`,`branch_id`,`id`", ct);
            if (climate && version < 26)
            {
                await AddColumnAsync(db, server, "ordem_equipamento_clima", "place_key",
                    "VARCHAR(36) GENERATED ALWAYS AS (JSON_UNQUOTE(JSON_EXTRACT(snapshot, '$.PlaceId'))) STORED", ct);
                await AddColumnAsync(db, server, "orcamento_clima", "place_id", "CHAR(36) NULL", ct);
                await AddUniqueKeyAsync(db, server, "ordem_documento", "ordem_documento_escopo", "`company_id`,`branch_id`,`id`", ct);
                await CreateTablesAsync(db, server, ["pmoc_local_clima", "pmoc_local_clima_emissao", "portal_clima_link"], ct);
            }
            if (climate && version < 27)
                await CreateTablesAsync(db, server, ["fiscal_emitente", "fiscal_rascunho", "fiscal_tentativa", "nfse_envio"], ct);
            if (climate && version < 28)
                await CreateTablesAsync(db, server, ["sensor_clima", "leitura_sensor_clima", "regra_alarme_clima", "alarme_clima"], ct);
            if (climate && version < 29) await UpgradeClimateModelReferencesAsync(db, server, ct);
            if (climate && version < 30)
            {
                await CreateTablesAsync(db, server, ["garantia_clima_regra"], ct);
                await AddColumnAsync(db, server, "garantia_clima", "automatic", "TINYINT(1) NOT NULL DEFAULT 0", ct);
            }
            if (climate && version is >= 26 and < 31) await UpgradeClimatePortalWarrantyAsync(db, server, ct);
            if (climate && version < 32)
            {
                await CreateTablesAsync(db, server, ["recorrencia_clima"], ct);
                await AddColumnAsync(db, server, "lancamento_clima", "recurrence_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "lancamento_clima", "category", "VARCHAR(80) NOT NULL DEFAULT ''", ct);
                var table = db.Table("lancamento_clima");
                await using var requiredClient = new MySqlCommand("""
                    SELECT IS_NULLABLE FROM information_schema.columns
                    WHERE table_schema = DATABASE() AND table_name = @table AND column_name = 'client_unit_id'
                    """, server);
                requiredClient.Parameters.AddWithValue("@table", table);
                if (await requiredClient.ExecuteScalarAsync(ct) is "NO")
                    await ExecuteAsync(server, $"ALTER TABLE `{table}` MODIFY COLUMN `client_unit_id` CHAR(36) NULL", ct);
                await AddUniqueKeyAsync(db, server, "lancamento_clima", "lancamento_recorrencia_vencimento",
                    "`company_id`,`branch_id`,`recurrence_id`,`due_on`", ct);
                await AddScopedForeignKeyAsync(db, server, "lancamento_clima", "lancamento_recorrencia_fk", "recorrencia_clima", "`recurrence_id`", "`id`", ct);
            }
            if (climate && version < 33) await UpgradeClimateCommissionsAsync(db, server, ct);
            if (climate && version < 34)
            {
                await CreateTablesAsync(db, server, ["renovacao_contrato_clima"], ct);
                await AddColumnAsync(db, server, "lancamento_clima", "contract_renewal_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "lancamento_clima", "mensalidade_renovacao_fk", "renovacao_contrato_clima",
                    "`contract_id`, `contract_renewal_id`", "`contract_id`, `id`", ct);
            }
            if (climate && version < 35)
                await CreateTablesAsync(db, server, ["renovacao_clima_assinatura"], ct);
            if (climate && version < 36)
                await CreateTablesAsync(db, server, ["atendimento_clima_qr", "atendimento_clima_solicitacao"], ct);
            if (climate && version < 37)
                await CreateTablesAsync(db, server, ["nfse_configuracao", "nfse_serie"], ct);
            if (climate && version < 38)
            {
                await AddColumnAsync(db, server, "preferencia_usuario", "climate_pressure_unit", "VARCHAR(3) NULL", ct);
                await AddColumnAsync(db, server, "preferencia_usuario", "climate_temperature_unit", "VARCHAR(1) NULL", ct);
            }
            if (climate && version < 39)
                await CreateTablesAsync(db, server, ["avaliacao_clima_config", "avaliacao_clima", "avaliacao_clima_limite"], ct);
            if (climate && version < 40)
                await AddColumnAsync(db, server, "evidencia_visita_clima", "sheet", "TINYINT(1) NOT NULL DEFAULT 0", ct);
            if (climate && version < 41)
                await AddColumnAsync(db, server, "registro_visita_clima", "repair_json", "JSON NULL", ct);
            if (climate && version < 42)
                await CreateTablesAsync(db, server, ["visita_conjunta_clima", "visita_conjunta_ordem_clima"], ct);
            if (climate && version < 43)
                await CreateTablesAsync(db, server, ["fechamento_clima", "fechamento_ordem_clima"], ct);
            if (climate && version < 44)
            {
                await CreateTablesAsync(db, server, ["pagamento_orcamento_clima", "pagamento_orcamento_clima_historico"], ct);
                await AddColumnAsync(db, server, "orcamento_clima", "payment_snapshot", "JSON NULL", ct);
                await AddColumnAsync(db, server, "portal_clima_link", "payment_presentation", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "portal_clima_link", "pix_revision", "CHAR(36) NULL", ct);
            }
            if (climate && version < 45)
            {
                await CreateTablesAsync(db, server, ["plano_manutencao_clima", "plano_manutencao_clima_revisao", "aplicacao_plano_clima", "leitura_horimetro_clima"], ct);
                await AddColumnAsync(db, server, "procedimento_clima", "from_maintenance_plan", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, "rotina_clima", "plan_application_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "rotina_clima", "calendar_days", "INT NULL", ct);
                await AddColumnAsync(db, server, "rotina_clima", "usage_interval_hours", "INT NULL", ct);
                await AddColumnAsync(db, server, "rotina_clima", "meter_target", "DECIMAL(14,2) NULL", ct);
                await AddColumnAsync(db, server, "rotina_clima", "meter_due", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, "rotina_clima_execucao", "usage_interval_hours", "INT NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "rotina_clima", "rotina_aplicacao_fk", "aplicacao_plano_clima", "`plan_application_id`", "`id`", ct);
            }
            if (climate && version < 46)
            {
                await CreateTablesAsync(db, server, ["pmoc_local_clima", "pmoc_local_clima_emissao"], ct);
                await UpgradeClimatePortalPmocAsync(db, server, ct);
            }
            if (climate && version < 47)
                await CreateTablesAsync(db, server, ["pendencia_peca_ordem_clima"], ct);
            if (climate && version < 48)
                await CreateTablesAsync(db, server, ["abertura_ordem_clima"], ct);
            if (climate && version < 49)
            {
                await AddColumnAsync(db, server, "orcamento_clima", "execution_time", "TIME NULL", ct);
                await AddColumnAsync(db, server, "orcamento_clima", "payment_terms", "VARCHAR(300) NOT NULL DEFAULT ''", ct);
                await AddColumnAsync(db, server, "orcamento_clima", "customer_notes", "VARCHAR(1000) NOT NULL DEFAULT ''", ct);
                await AddScopedForeignKeyAsync(db, server, "orcamento_clima", "orcamento_local_escopo", "local_climatizado",
                    "`place_id`", "`id`", ct);
            }
            if (climate && version < 50)
                await CreateTablesAsync(db, server, ["acesso_cliente_clima", "sessao_cliente_clima"], ct);
            if (climate && version < 51)
            {
                await AddColumnAsync(db, server, "local_climatizado", "city", "VARCHAR(120) NULL", ct);
                await AddColumnAsync(db, server, "local_climatizado", "state", "VARCHAR(2) NULL", ct);
            }
            if (climate && version < 52)
            {
                await AddColumnAsync(db, server, "ambiente_climatizado", "room_type", "VARCHAR(32) NULL", ct);
                await AddColumnAsync(db, server, "ambiente_climatizado", "fixed_occupants", "INT NULL", ct);
                await AddColumnAsync(db, server, "ambiente_climatizado", "floating_occupants", "INT NULL", ct);
                await AddColumnAsync(db, server, "ambiente_climatizado", "outside_air", "VARCHAR(40) NULL", ct);
                await AddColumnAsync(db, server, "ambiente_climatizado", "target_temperature", "DECIMAL(6,2) NULL", ct);
                await AddColumnAsync(db, server, "ambiente_climatizado", "minimum_temperature", "DECIMAL(6,2) NULL", ct);
                await AddColumnAsync(db, server, "ambiente_climatizado", "maximum_temperature", "DECIMAL(6,2) NULL", ct);
                await AddColumnAsync(db, server, "ambiente_climatizado", "target_humidity", "DECIMAL(5,2) NULL", ct);
            }
            if (climate && version < 53)
            {
                await AddColumnAsync(db, server, "equipamento_climatizacao", "tag_number", "SMALLINT UNSIGNED NULL", ct);
                await AddColumnAsync(db, server, "equipamento_climatizacao", "warranty_until", "DATE NULL", ct);
                await AddColumnAsync(db, server, "equipamento_climatizacao", "replacement_estimate", "DECIMAL(12,2) NULL", ct);
                await AddColumnAsync(db, server, "equipamento_climatizacao", "operating_mode", "VARCHAR(60) NULL", ct);
                await AddColumnAsync(db, server, "equipamento_climatizacao", "criticality", "VARCHAR(12) NULL", ct);
                await AddColumnAsync(db, server, "equipamento_climatizacao", "rated_capacity", "DECIMAL(10,2) NULL", ct);
                await AddColumnAsync(db, server, "equipamento_climatizacao", "rated_unit", "VARCHAR(10) NULL", ct);
                await AddColumnAsync(db, server, "equipamento_climatizacao", "air_filter", "VARCHAR(100) NULL", ct);
                await AddColumnAsync(db, server, "equipamento_climatizacao", "voltage", "VARCHAR(40) NULL", ct);
                await AddColumnAsync(db, server, "equipamento_climatizacao", "current", "DECIMAL(8,2) NULL", ct);
                await AddColumnAsync(db, server, "equipamento_climatizacao", "position", "VARCHAR(300) NULL", ct);
            }
            if (climate && version < 54)
                await CreateTablesAsync(db, server, ["placa_clima"], ct);
            if (climate && version < 55)
                await CreateTablesAsync(db, server, ["plano_local_clima_emissao"], ct);
            if (climate && version < 56)
            {
                const string type = "classificacao_modelo";
                await ExecuteAsync(server, $"ALTER TABLE `{db.Table("modelo_climatizacao")}` MODIFY COLUMN `kind` VARCHAR(80) NOT NULL", ct);
                await AddColumnAsync(db, server, type, "includes_in_pmoc", "TINYINT(1) NOT NULL DEFAULT TRUE", ct);
                await AddColumnAsync(db, server, type, "automatically_suggest_plan", "TINYINT(1) NOT NULL DEFAULT TRUE", ct);
                await AddColumnAsync(db, server, type, "suggested_maintenance_plan_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, type, "tipo_plano_sugerido_fk", "plano_manutencao_clima",
                    "`suggested_maintenance_plan_id`", "`id`", ct);
            }
            if (climate && version < 57)
                await CreateTablesAsync(db, server, ["assinatura_monitoramento_clima", "assinatura_monitoramento_ponto_clima",
                    "assinatura_monitoramento_fatura_clima"], ct);
            if (climate && version < 58)
            {
                await CreateTablesAsync(db, server, ["caixa_conta_clima"], ct);
                await AddColumnAsync(db, server, "baixa_clima", "cash_account_id", "CHAR(36) NULL", ct);
                await AddIndexAsync(db, server, "baixa_clima", "baixa_conta_data", "`company_id`,`branch_id`,`cash_account_id`,`paid_on`", ct, unique: false);
                await AddScopedForeignKeyAsync(db, server, "baixa_clima", "baixa_conta_fk", "caixa_conta_clima", "`cash_account_id`", "`id`", ct);
            }
            if (climate && version < 59)
            {
                foreach (var (table, constraint) in new[] { ("lancamento_clima", "lancamento_categoria_fk"), ("recorrencia_clima", "recorrencia_categoria_fk") })
                {
                    await AddColumnAsync(db, server, table, "financial_category_id", "CHAR(36) NULL", ct);
                    await AddScopedForeignKeyAsync(db, server, table, constraint, "categoria_financeira_clima",
                        "`kind`, `financial_category_id`", "`kind`, `id`", ct);
                }
                await AddIndexAsync(db, server, "lancamento_clima", "lancamento_categoria_data",
                    "`company_id`,`branch_id`,`financial_category_id`,`due_on`", ct, unique: false);
            }
            if (climate && version < 60)
            {
                foreach (var (table, prefix) in new[] { ("lancamento_clima", "lancamento"), ("recorrencia_clima", "recorrencia") })
                {
                    await AddColumnAsync(db, server, table, "supplier_id", "CHAR(36) NULL", ct);
                    await AddColumnAsync(db, server, table, "supplier_name", "VARCHAR(150) NOT NULL DEFAULT ''", ct);
                    await AddScopedForeignKeyAsync(db, server, table, prefix + "_fornecedor_fk", "fornecedor_clima", "`supplier_id`", "`id`", ct);
                    await EnsureConstraintAsync(server, db.Table(table), db.Table(prefix + "_fornecedor_ck"),
                        "CHECK (supplier_id IS NULL OR kind = 'Despesa')", ct);
                }
                await AddIndexAsync(db, server, "lancamento_clima", "lancamento_fornecedor_data",
                    "`company_id`,`branch_id`,`supplier_id`,`due_on`", ct, unique: false);
            }
            if (climate && version < 61)
            {
                foreach (var (table, prefix) in new[] { ("lancamento_clima", "lancamento"), ("recorrencia_clima", "recorrencia"), ("custo_clima", "custo") })
                {
                    await AddColumnAsync(db, server, table, "cost_center_id", "CHAR(36) NULL", ct);
                    if (prefix != "custo")
                        await AddColumnAsync(db, server, table, "cost_center_name", "VARCHAR(120) NOT NULL DEFAULT ''", ct);
                    await AddScopedForeignKeyAsync(db, server, table, prefix + "_centro_fk", "centro_custo_clima", "`cost_center_id`", "`id`", ct);
                }
                await AddIndexAsync(db, server, "lancamento_clima", "lancamento_centro_data",
                    "`company_id`,`branch_id`,`cost_center_id`,`due_on`", ct, unique: false);
                await AddIndexAsync(db, server, "baixa_clima", "baixa_periodo", "`company_id`,`branch_id`,`paid_on`", ct, unique: false);
            }
            if (climate && version < 63) await UpgradeClimateInvoiceDirectoryAsync(db, server, ct);
            if (climate && version < 64)
                await CreateTablesAsync(db, server, ["conexao_sitrad_clima", "ponto_sitrad_clima"], ct);
            if (climate && version < 65)
                await CreateTablesAsync(db, server, ["modelo_acesso_clima", "convite_modelo_acesso_clima"], ct);
            if (climate && version < 66)
            {
                const string table = "lancamento_clima";
                await AddColumnAsync(db, server, table, "note", "VARCHAR(1000) NULL", ct);
                await AddColumnAsync(db, server, table, "installment_root_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, table, "installment_number", "TINYINT UNSIGNED NULL", ct);
                await AddColumnAsync(db, server, table, "installment_count", "TINYINT UNSIGNED NULL", ct);
                await AddColumnAsync(db, server, table, "submission_hash", "VARCHAR(64) NULL", ct);
                await AddUniqueKeyAsync(db, server, table, "lancamento_parcela_unica",
                    "`company_id`,`branch_id`,`installment_root_id`,`installment_number`", ct);
                await AddScopedForeignKeyAsync(db, server, table, "lancamento_parcela_fk", table, "`installment_root_id`", "`id`", ct);
                await EnsureConstraintAsync(server, db.Table(table), db.Table("lancamento_parcela_ck"), "CHECK ((installment_root_id IS NULL AND installment_number IS NULL AND installment_count IS NULL) OR (installment_number IS NOT NULL AND installment_count IS NOT NULL AND installment_count BETWEEN 2 AND 24 AND installment_number BETWEEN 1 AND installment_count AND ((installment_number = 1 AND installment_root_id IS NULL AND submission_hash IS NOT NULL) OR (installment_number > 1 AND installment_root_id IS NOT NULL))))", ct);
            }
            if (climate && version < 67)
            {
                await AddColumnAsync(db, server, "movimento_peca_clima", "location_snapshot", "VARCHAR(150) NULL", ct);
                await AddColumnAsync(db, server, "movimento_peca_clima", "withdrawal_request_hash", "VARCHAR(64) NULL", ct);
            }
            if (climate && version < 68)
            {
                await AddColumnAsync(db, server, "peca_clima", "product_source_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "peca_clima", "peca_produto_origem_fk", "peca_clima", "`product_source_id`", "`id`", ct);
                await AddColumnAsync(db, server, "movimento_peca_clima", "registration_request_hash", "VARCHAR(64) NULL", ct);
            }
            if (climate && version < 69)
            {
                const string table = "assinatura_monitoramento_clima";
                await AddColumnAsync(db, server, table, "plan_code", "VARCHAR(40) NULL", ct);
                await AddColumnAsync(db, server, table, "plan_name", "VARCHAR(120) NULL", ct);
                await AddColumnAsync(db, server, table, "plan_point_limit", "INT NULL", ct);
                await AddColumnAsync(db, server, table, "offer_email_job_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, table, "offer_whats_app_job_id", "CHAR(36) NULL", ct);
            }
            if (climate && version < 70)
            {
                const string equipment = "equipamento_climatizacao";
                await AddColumnAsync(db, server, "cliente_endereco", "complement", "VARCHAR(100) NULL", ct);
                await AddColumnAsync(db, server, equipment, "minimum_temperature", "DECIMAL(6,2) NULL", ct);
                await AddColumnAsync(db, server, equipment, "maximum_temperature", "DECIMAL(6,2) NULL", ct);
                await ExecuteAsync(server, $"ALTER TABLE `{db.Table(equipment)}` MODIFY COLUMN `capacity` INT NULL", ct);
            }
            if (climate && version < 71)
            {
                const string site = "local_climatizado";
                await AddColumnAsync(db, server, "cliente", "climate_person_type", "VARCHAR(12) NULL", ct);
                await AddColumnAsync(db, server, "cliente_unidade", "climate_phone", "VARCHAR(30) NULL", ct);
                await AddColumnAsync(db, server, "perfil_documental_clima", "preventive_mode", "VARCHAR(20) NULL", ct);
                await AddColumnAsync(db, server, site, "postal_code", "VARCHAR(9) NULL", ct);
                await AddColumnAsync(db, server, site, "street", "VARCHAR(150) NULL", ct);
                await AddColumnAsync(db, server, site, "number", "VARCHAR(20) NULL", ct);
                await AddColumnAsync(db, server, site, "complement", "VARCHAR(100) NULL", ct);
                await AddColumnAsync(db, server, site, "district", "VARCHAR(100) NULL", ct);
                await AddColumnAsync(db, server, site, "phone", "VARCHAR(30) NULL", ct);
                await AddColumnAsync(db, server, site, "preventive_mode", "VARCHAR(20) NULL", ct);
                await AddColumnAsync(db, server, site, "observation", "VARCHAR(1000) NULL", ct);
            }
            if (climate && version < 72)
            {
                const string profile = "perfil_documental_clima";
                await AddColumnAsync(db, server, profile, "require_attendance_photo", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, profile, "require_customer_signature", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, "ordem", "climate_evidence_version", "INT NULL", ct);
                await AddColumnAsync(db, server, "ordem", "climate_require_attendance_photo", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await AddColumnAsync(db, server, "ordem", "climate_require_customer_signature", "TINYINT(1) NOT NULL DEFAULT 0", ct);
            }
            if (climate && version < 73)
            {
                const string order = "ordem";
                await AddColumnAsync(db, server, "perfil_documental_clima", "deadline_rules", "JSON NULL", ct);
                await AddColumnAsync(db, server, order, "climate_deadline_rules", "JSON NULL", ct);
                await AddColumnAsync(db, server, order, "climate_timing_priority", "VARCHAR(24) NULL", ct);
                await AddColumnAsync(db, server, order, "climate_arrival_due", "DATETIME(6) NULL", ct);
                await AddColumnAsync(db, server, order, "climate_resolution_due", "DATETIME(6) NULL", ct);
                await AddColumnAsync(db, server, order, "climate_arrived_at", "DATETIME(6) NULL", ct);
                await AddColumnAsync(db, server, order, "climate_resolved_at", "DATETIME(6) NULL", ct);
            }
            if (climate && version < 74)
                await AddColumnAsync(db, server, "perfil_documental_clima", "show_customer_maintenance_spending", "TINYINT(1) NOT NULL DEFAULT 0", ct);
            if (climate && version < 75)
                await AddColumnAsync(db, server, "perfil_documental_clima", "accept_qr_service_requests", "TINYINT(1) NOT NULL DEFAULT 1", ct);
            if (climate && version < 76) await CreateTablesAsync(db, server, ["modelo_clima_favorito"], ct);
            if (climate && version < 77)
                await AddColumnAsync(db, server, "equipamento_climatizacao", "additional_fields_json", "JSON NULL", ct);
            if (climate && version < 78) await CreateTablesAsync(db, server, ["assinatura_tonni_oferta", "assinatura_tonni_fatura"], ct);
            if (climate && version < 79)
                await AddColumnAsync(db, server, "preferencia_usuario", "climate_pinned_screens", "JSON NULL", ct);
            if (climate && version < 80)
                await ExecuteAsync(server, $"ALTER TABLE `{db.Table("ambiente_climatizado")}` MODIFY COLUMN `place_id` CHAR(36) NULL", ct);
            if (climate && version < 81)
                await AddColumnAsync(db, server, "preferencia_usuario", "climate_order_directory_preferences", "JSON NULL", ct);
            if (climate && version < 82)
            {
                await AddColumnAsync(db, server, "perfil_documental_clima", "quote_style", "VARCHAR(20) NULL", ct);
                await AddColumnAsync(db, server, "orcamento_clima", "presentation_snapshot", "JSON NULL", ct);
            }
            if (climate && version < 83)
            {
                await AddColumnAsync(db, server, "perfil_documental_clima", "order_report_policy", "JSON NULL", ct);
                await AddColumnAsync(db, server, "ordem_documento", "climate_report_layout", "JSON NULL", ct);
            }
            if (climate && version < 84) await CreateTablesAsync(db, server, ["relatorio_periodo_clima", "relatorio_periodo_ordem_clima"], ct);
            if (climate && version < 85) await CreateTablesAsync(db, server, ["tecnico_clima"], ct);
            if (climate && version < 86) await CreateTablesAsync(db, server, ["servico_catalogo_clima"], ct);
            if (climate && version < 87)
            {
                const string plan = "plano_local_clima_emissao";
                var table = db.Table(plan);
                await AddColumnAsync(db, server, plan, "replaces_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, plan, "revoked", "DATETIME(6) NULL", ct);
                await AddColumnAsync(db, server, plan, "revocation_reason", "VARCHAR(400) NULL", ct);
                await AddColumnAsync(db, server, plan, "verification_hash", "CHAR(64) CHARACTER SET ascii NULL", ct);
                await AddUniqueKeyAsync(db, server, plan, "plano_clima_verificacao", "`verification_hash`", ct);
                await AddUniqueKeyAsync(db, server, plan, "plano_clima_sucessor", "`company_id`,`branch_id`,`place_id`,`includes_cost`,`replaces_id`", ct);
                await AddUniqueKeyAsync(db, server, plan, "plano_clima_revisao_escopo", "`company_id`,`branch_id`,`place_id`,`includes_cost`,`id`", ct);
                await EnsureConstraintAsync(server, table, "clima_plano_revisao_fk",
                    $"FOREIGN KEY (`company_id`,`branch_id`,`place_id`,`includes_cost`,`replaces_id`) REFERENCES `{table}` (`company_id`,`branch_id`,`place_id`,`includes_cost`,`id`) ON DELETE RESTRICT", ct);
            }
            if (climate && version < 88) await CreateTablesAsync(db, server, ["visita_preventiva_clima", "visita_preventiva_ordem_clima"], ct);
            if (climate && version < 89)
                await AddColumnAsync(db, server, "perfil_documental_clima", "provider_details", "JSON NULL", ct);
            if (climate && version < 90)
            {
                const string models = "modelo_climatizacao";
                await AddColumnAsync(db, server, models, "model_code", "VARCHAR(64) NULL", ct);
                await AddUniqueKeyAsync(db, server, models, "modelo_codigo_uk", "`company_id`, `branch_id`, `manufacturer_id`, `model_code`", ct);
            }
            if (climate && version < 91) await CreateTablesAsync(db, server, ["conta_propria_clima"], ct);
            if (climate && version < 92)
                await CreateTablesAsync(db, server, ["loja_placa_oferta", "loja_placa_pedido", "loja_placa_item", "loja_placa_evento"], ct);
            if (climate && version < 93) await CreateTablesAsync(db, server, ["loja_placa_revisao"], ct);
            if (climate && version < 94) await UpgradeClimateTeamModelsAsync(db, server, ct);
            if (climate && version < 95)
            {
                const string client = "cliente_unidade";
                await AddColumnAsync(db, server, client, "climate_notes", "VARCHAR(2000) NULL", ct);
                await AddColumnAsync(db, server, client, "climate_alarm_automatic_order", "TINYINT(1) NULL", ct);
                await AddColumnAsync(db, server, client, "climate_alarm_order_assignee_id", "CHAR(36) NULL", ct);
                await EnsureConstraintAsync(server, db.Table(client), db.Table("cliente_alarme_responsavel_fk"),
                    $"FOREIGN KEY (`company_id`, `branch_id`, `climate_alarm_order_assignee_id`) REFERENCES `{db.Table("vinculo")}` (`company_id`, `branch_id`, `account_id`) ON DELETE RESTRICT", ct);
                await EnsureConstraintAsync(server, db.Table(client), db.Table("cliente_alarme_automatico_ck"), """
                    CHECK (((climate_alarm_automatic_order IS NULL OR climate_alarm_automatic_order = 0) AND climate_alarm_order_assignee_id IS NULL)
                        OR (climate_alarm_automatic_order IS NOT NULL AND climate_alarm_automatic_order = 1 AND climate_alarm_order_assignee_id IS NOT NULL))
                    """, ct);
                await AddColumnAsync(db, server, "perfil_documental_clima", "use_sensor_automatic_orders", "TINYINT(1) NULL", ct);
                await AddColumnAsync(db, server, "alarme_clima", "automatic_order_decision", "VARCHAR(140) NULL", ct);
            }
            if (climate && version < 96)
            {
                await AddColumnAsync(db, server, "perfil_documental_clima", "alarm_order_options", "JSON NULL", ct);
                await AddColumnAsync(db, server, "leitura_sensor_clima", "equipment_running", "TINYINT(1) NULL", ct);
                await AddColumnAsync(db, server, "regra_alarme_clima", "scenario", "VARCHAR(30) NOT NULL DEFAULT 'fora-da-faixa'", ct);
                await AddColumnAsync(db, server, "regra_alarme_clima", "variation", "DECIMAL(8,3) NULL", ct);
                await AddColumnAsync(db, server, "alarme_clima", "scenario", "VARCHAR(30) NOT NULL DEFAULT 'fora-da-faixa'", ct);
                await AddColumnAsync(db, server, "alarme_clima", "scenario_evidence", "VARCHAR(280) NULL", ct);
                await AddColumnAsync(db, server, "alarme_clima", "order_diagnosis", "VARCHAR(400) NULL", ct);
            }
            if (climate && version < 97) await UpgradeClimateCommunicationAlarmsAsync(db, server, ct);
            if (climate && version < 98)
                await AddColumnAsync(db, server, "abertura_ordem_clima", "commercial_details", "JSON NULL", ct);
            if (climate && version < 99)
            {
                await CreateTablesAsync(db, server, ["rascunho_ordem_clima"], ct);
                await AddColumnAsync(db, server, "abertura_ordem_clima", "service_address", "JSON NULL", ct);
            }
            if (solar && version < 14)
            {
                await AddUniqueKeyAsync(db, server, "cadastro_item", "cadastro_item_escopo_unico", "`company_id`,`branch_id`,`id`", ct);
                await CreateTablesAsync(db, server, ["unidade_consumidora_solar", "premissa_solar", "conta_referencia_solar",
                    "oportunidade_solar", "oportunidade_solar_evento", "ordem_origem_solar"], ct);
            }
            if (solar && version < 15)
                await CreateTablesAsync(db, server, ["item_projeto_solar", "fonte_geracao_solar", "dimensionamento_solar"], ct);
            if (solar && version < 16)
            {
                await AddUniqueKeyAsync(db, server, "dimensionamento_solar", "dimensionamento_ordem_unico", "`company_id`,`branch_id`,`order_id`,`id`", ct);
                await CreateTablesAsync(db, server, ["arranjo_solar"], ct);
            }
            if (solar && version < 17)
                await CreateTablesAsync(db, server, ["comparativo_solar"], ct);
            if (solar && version < 18)
                await CreateTablesAsync(db, server, ["proposta_solar", "proposta_solar_revisao"], ct);
            if (solar && version < 19)
            {
                await AddUniqueKeyAsync(db, server, "proposta_solar_revisao", "revisao_proposta_ordem_unico", "`company_id`,`branch_id`,`order_id`,`id`", ct);
                await CreateTablesAsync(db, server, ["aceite_solar", "projeto_fotovoltaico"], ct);
            }
            if (solar && version < 20)
            {
                await AddUniqueKeyAsync(db, server, "projeto_fotovoltaico", "projeto_solar_ordem_unico", "`company_id`,`branch_id`,`order_id`,`id`", ct);
                await CreateTablesAsync(db, server, ["instalacao_solar_tarefa", "instalacao_solar_foto"], ct);
            }
            if (solar && version < 21)
                await CreateTablesAsync(db, server, ["documento_tecnico_solar", "revisao_documento_solar"], ct);
            if (solar && version < 22)
                await CreateTablesAsync(db, server, ["homologacao_solar", "homologacao_solar_historico"], ct);
            if (solar && version < 23)
            {
                await CreateTablesAsync(db, server, ["material_comercial_solar", "revisao_comercial_solar"], ct);
                await AddColumnAsync(db, server, "oportunidade_solar", "campaign_revision_id", "CHAR(36) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "oportunidade_solar", "oportunidade_campanha_fk", "revisao_comercial_solar",
                    "`campaign_revision_id`", "`id`", ct);
            }
            if (rental && version < 27) await CreateTablesAsync(db, server, ["caixa_conta"], ct);
            if (rental && version < 14)
            {
                await AddUniqueKeyAsync(db, server, "cadastro_item", "cadastro_item_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["manutencao_acervo"], ct);
            }
            if (rental && version < 15) await CreateTablesAsync(db, server, ["tarifa_locacao", "orcamento_locacao"], ct);
            if (rental && version < 16)
            {
                await AddUniqueKeyAsync(db, server, "orcamento_locacao", "orcamento_locacao_escopo", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["reserva_carteira", "reserva_carteira_item"], ct);
                await BackfillRentalBookingsAsync(db, server, ct);
            }
            if (rental && version < 17) await CreateTablesAsync(db, server, ["alteracao_contrato_locacao"], ct);
            if (rental && version < 18) await CreateTablesAsync(db, server, ["catalogo_publicacao", "catalogo_equipamento", "catalogo_solicitacao"], ct);
            if (rental && version < 19) await CreateTablesAsync(db, server, ["agenda_entrega_locacao"], ct);
            if (rental && version < 20)
            {
                await AddUniqueKeyAsync(db, server, "reserva", "reserva_unidade_escopo", "company_id, branch_id, order_id, id", ct);
                await CreateTablesAsync(db, server, ["devolucao_unidade_locacao"], ct);
            }
            if (rental && version < 21) await CreateTablesAsync(db, server, ["conta_receber", "conta_receber_parcela", "conta_receber_baixa"], ct);
            if (rental && version < 22) await CreateTablesAsync(db, server, ["fornecedor_oficina"], ct);
            if (rental && version < 31) await CreateTablesAsync(db, server, ["categoria_financeira"], ct);
            if (solar && version < 24) await CreateTablesAsync(db, server, ["entrega_tecnica_solar"], ct);
            if (solar && version < 25) await AddColumnAsync(db, server, "unidade", "solar_proposal_defaults_json", "JSON NULL", ct);
            if (solar && version < 26)
            {
                const string solarRevision = "proposta_solar_revisao";
                await AddColumnAsync(db, server, solarRevision, "share_hash", "VARCHAR(64) COLLATE utf8mb4_bin NULL", ct);
                await AddColumnAsync(db, server, solarRevision, "share_secret", "VARCHAR(512) NULL", ct);
                await AddColumnAsync(db, server, solarRevision, "share_until", "DATE NULL", ct);
                await AddColumnAsync(db, server, solarRevision, "share_revoked_at", "DATETIME(6) NULL", ct);
                await AddUniqueKeyAsync(db, server, solarRevision, "proposta_solar_link_unico", "`share_hash`", ct);
            }
            if (solar && version < 27)
            {
                await AddColumnAsync(db, server, "unidade", "solar_handover_term_json", "JSON NULL", ct);
                await AddColumnAsync(db, server, "entrega_tecnica_solar", "term_settings_json", "JSON NULL", ct);
            }
            if (solar && version < 28)
            {
                const string handover = "entrega_tecnica_solar";
                await AddColumnAsync(db, server, handover, "term_share_hash", "VARCHAR(64) COLLATE utf8mb4_bin NULL", ct);
                await AddColumnAsync(db, server, handover, "term_share_secret", "VARCHAR(512) NULL", ct);
                await AddColumnAsync(db, server, handover, "term_share_until", "DATE NULL", ct);
                await AddColumnAsync(db, server, handover, "term_share_revoked_at", "DATETIME(6) NULL", ct);
                await AddColumnAsync(db, server, handover, "term_share_version", "INT NOT NULL DEFAULT 0", ct);
                await AddUniqueKeyAsync(db, server, handover, "entrega_solar_termo_link_unico", "`term_share_hash`", ct);
            }
            if (solar && version < 29)
            {
                const string handover = "entrega_tecnica_solar";
                await AddColumnAsync(db, server, handover, "term_code", "VARCHAR(5) COLLATE utf8mb4_bin NULL", ct);
                await AddUniqueKeyAsync(db, server, handover, "entrega_solar_numero_termo_unico", "company_id, branch_id, term_code", ct);
            }
            if (solar && version < 30)
            {
                await AddUniqueKeyAsync(db, server, "ordem_documento", "ordem_documento_escopo_unico", "company_id, branch_id, order_id, id", ct);
                await CreateTablesAsync(db, server, ["termo_solar_assinatura"], ct);
            }
            if (solar && version < 31) await CreateTablesAsync(db, server, ["conexao_meta_solar"], ct);
            if (solar && version < 32) await CreateTablesAsync(db, server, ["contato_meta_solar"], ct);
            if (solar && version < 33)
            {
                await AddColumnAsync(db, server, "unidade", "solar_proposal_tracking_json", "JSON NULL", ct);
                await CreateTablesAsync(db, server, ["medicao_proposta_solar"], ct);
            }
            if (solar && version < 34) await CreateTablesAsync(db, server, ["empresa_exportacao_solar", "empresa_exportacao_solar_parte"], ct);
            if (solar && version < 35) await AddColumnAsync(db, server, "empresa", "solar_closed_at", "DATETIME(6) NULL", ct);
            if (solar && version < 36) await UpgradeSolarCompanyPurgeAsync(db, server, ct);
            if (solar && version < 37) await CreateTablesAsync(db, server, ["plano_solar_oferta", "plano_solar_fatura"], ct);
            if (solar && version < 38)
            {
                await AddColumnAsync(db, server, "empresa", "solar_legacy_modules", "TINYINT(1) NOT NULL DEFAULT 1", ct);
                await ExecuteAsync(server, $"ALTER TABLE `{db.Table("empresa")}` ALTER COLUMN `solar_legacy_modules` SET DEFAULT 0", ct);
                await AddColumnAsync(db, server, "plano_solar_oferta", "modules", "JSON NULL", ct);
                await AddColumnAsync(db, server, "plano_solar_fatura", "modules", "JSON NULL", ct);
                await CreateTablesAsync(db, server, ["plano_solar_cupom", "plano_solar_cupom_empresa"], ct);
            }
            if (solar && version < 39)
            {
                await AddColumnAsync(db, server, "plano_solar_fatura", "upgrade_from_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "plano_solar_fatura", "upgrade_terms", "JSON NULL", ct);
                await AddColumnAsync(db, server, "plano_solar_fatura", "replaced_at", "DATETIME(6) NULL", ct);
            }
            if (solar && version < 40)
                await UpgradeSolarPixAsync(db, server, ct);
            if (solar && version < 41)
            {
                await AddColumnAsync(db, server, "convite", "solar_team_starts_active", "TINYINT(1) NULL", ct);
                await AddColumnAsync(db, server, "convite", "solar_team_profile", "TEXT NULL", ct);
                await AddColumnAsync(db, server, "convite", "solar_team_avatar", "MEDIUMBLOB NULL", ct);
                await AddColumnAsync(db, server, "vinculo", "solar_team_name", "VARCHAR(150) NULL", ct);
                await AddColumnAsync(db, server, "vinculo", "solar_team_origin", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "vinculo", "solar_team_profile", "TEXT NULL", ct);
                await AddColumnAsync(db, server, "vinculo", "solar_team_avatar", "MEDIUMBLOB NULL", ct);
            }
            if (solar && version < 42)
            {
                await AddColumnAsync(db, server, "revisao_documento_solar", "mandate_signer_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "revisao_documento_solar", "mandate_signature", "JSON NULL", ct);
            }
            if (rental && version < 23)
                await CreateTablesAsync(db, server, ["compra_locacao", "compra_locacao_item", "compra_locacao_recebimento", "compra_locacao_acervo"], ct);
            if (rental && version < 22) await CreateTablesAsync(db, server, ["conta_pagar", "conta_pagar_parcela",
                "conta_pagar_pagamento", "caixa_lancamento", "caixa_fechamento"], ct);
            if (rental && version < 23)
                await AddScopedForeignKeyAsync(db, server, "conta_pagar", "pagar_compra_locacao_fk", "compra_locacao", "`purchase_id`", "`id`", ct);
            if (rental && version < 24)
            {
                await AddUniqueKeyAsync(db, server, "ordem_documento", "locacao_emissao_ordem_uk", "`company_id`, `branch_id`, `order_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["documento_locacao", "lembrete_locacao"], ct);
            }
            if (rental && version < 25) await CreateTablesAsync(db, server, ["categoria_acervo", "perfil_acervo_locacao"], ct);
            if (rental && version < 26)
            {
                foreach (var table in new[] { "perfil_acervo_locacao", "reserva" })
                {
                    await AddColumnAsync(db, server, table, "damage_fee", "DECIMAL(14,2) NOT NULL DEFAULT 0", ct);
                    await AddColumnAsync(db, server, table, "cleaning_fee", "DECIMAL(14,2) NOT NULL DEFAULT 0", ct);
                }
                await AddColumnAsync(db, server, "devolucao_unidade_locacao", "cleaning_required", "TINYINT(1) NOT NULL DEFAULT 0", ct);
            }
            if (rental && version < 27)
            {
                foreach (var (source, constraint) in new[] { ("caixa_lancamento", "caixa_conta_lanc_fk"),
                    ("conta_receber_baixa", "caixa_conta_baixa_fk"), ("conta_pagar_pagamento", "caixa_conta_pgto_fk") })
                {
                    await AddColumnAsync(db, server, source, "cash_account_id", "CHAR(36) NULL", ct);
                    await AddScopedForeignKeyAsync(db, server, source, constraint, "caixa_conta", "`cash_account_id`", "`id`", ct);
                }
            }
            if (rental && version < 28) await CreateTablesAsync(db, server, ["catalogo_apresentacao"], ct);
            if (rental && version < 29) await UpgradeRentalAssetCategoriesAsync(db, server, ct);
            if (rental && version < 30) await CreateTablesAsync(db, server, ["local_operacional"], ct);
            if (rental && version < 31)
            {
                await AddColumnAsync(db, server, "caixa_lancamento", "financial_category_id", "CHAR(36) NULL", ct);
                await ExecuteAsync(server, $"ALTER TABLE `{db.Table("caixa_lancamento")}` MODIFY COLUMN `category` VARCHAR(80) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "caixa_lancamento", "caixa_categoria_financeira_fk", "categoria_financeira",
                    "`financial_category_id`", "`id`", ct);
            }
            if (rental && version < 32)
            {
                await CreateTablesAsync(db, server, ["regra_encargo_locacao"], ct);
                await AddColumnAsync(db, server, "conta_receber", "rental_charge_terms", "JSON NULL", ct);
                foreach (var table in new[] { "conta_receber", "conta_receber_parcela" })
                    await AddColumnAsync(db, server, table, "closed_principal_charges", "DECIMAL(16,2) NOT NULL DEFAULT 0", ct);
                foreach (var column in new[] { "principal_amount", "penalty_amount", "late_interest_amount" })
                    await AddColumnAsync(db, server, "conta_receber_baixa", column, "DECIMAL(16,2) NULL", ct);
            }
            if (rental && version < 33) await CreateTablesAsync(db, server, ["importacao_csv_locacao"], ct);
            if (rental && version < 34) await CreateTablesAsync(db, server, ["relatorio_agendado", "relatorio_agendado_execucao"], ct);
            if (rental && version < 35) await CreateTablesAsync(db, server, ["modulo_locacao"], ct);
            if (rental && version < 36) await CreateTablesAsync(db, server, ["meu_plano", "meu_plano_fatura", "meu_plano_pagamento"], ct);
            if (rental && version < 37) await CreateTablesAsync(db, server, ["agenda_google_locacao", "agenda_google_evento"], ct);
            if (rental && version < 38) await AddColumnAsync(db, server, "relatorio_agendado", "selection_json", "JSON NULL", ct);
            if (rental && version < 39) await CreateTablesAsync(db, server, ["relatorio_favorito"], ct);
            if (rental && version < 40)
            {
                await AddColumnAsync(db, server, "categoria_financeira", "dre_line", "VARCHAR(24) NULL", ct);
                await AddColumnAsync(db, server, "conta_pagar", "dre_line", "VARCHAR(24) NULL", ct);
                await CreateTablesAsync(db, server, ["dre_ajuste"], ct);
            }
            if (rental && version < 44)
            {
                await AddColumnAsync(db, server, "empresa", "rental_closed_at", "DATETIME(6) NULL", ct);
                await CreateTablesAsync(db, server, ["encerramento_conta"], ct);
            }
            if (rental && version < 43)
            {
                await AddColumnAsync(db, server, "lembrete_locacao", "automatic_on", "DATE NULL", ct);
                await AddColumnAsync(db, server, "lembrete_locacao", "automatic_part", "INT NULL", ct);
                await CreateTablesAsync(db, server, ["aviso_diario_locacao"], ct);
            }
            if (rental && version < 41)
            {
                await AddColumnAsync(db, server, "cliente_unidade", "rental_registered_at", "DATETIME(6) NULL", ct);
                await ExecuteAsync(server, $"""
                    UPDATE `{db.Table("cliente_unidade")}` AS unit
                    JOIN (
                        SELECT company_id, branch_id, entity_id,
                            MIN(CASE WHEN action = 'cliente.salvar' THEN created END) AS first_save,
                            COUNT(*) AS changes
                        FROM `{db.Table("auditoria")}`
                        WHERE action IN ('cliente.salvar', 'cliente.editar', 'cliente.arquivar', 'cliente.restaurar')
                            AND result = 'permitido'
                        GROUP BY company_id, branch_id, entity_id
                    ) AS history ON history.company_id = unit.company_id AND history.branch_id = unit.branch_id
                        AND history.entity_id = unit.client_id
                    SET unit.rental_registered_at = history.first_save
                    WHERE unit.rental_registered_at IS NULL AND history.first_save IS NOT NULL AND history.changes = unit.version
                    """, ct);
            }
            if (workshop && version < 24)
            {
                await AddUniqueKeyAsync(db, server, "cadastro_item", "cadastro_item_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["recebimento_oficina", "recebimento_extintor", "inspecao_extintor", "agenda_oficina"], ct);
                await AddUniqueKeyAsync(db, server, "agenda_oficina", "agenda_oficina_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["plano_recarga", "plano_recarga_compromisso"], ct);
                await AddWorkshopMovementColumnsAsync(db, server, ct);
                await CreateTablesAsync(db, server, ["material_oficina", "servico_extintor", "inventario_oficina",
                    "inventario_oficina_item", "fornecedor_oficina", "compra_oficina", "compra_oficina_item",
                    "compra_oficina_entrada", "material_oficina_movimento"], ct);
                await UpgradeWorkshopMovementLinksAsync(db, server, ct);
                await AddWorkshopMovementLinkAsync(db, server, "mat_mov_inventario_fk", "inventario_oficina_item",
                    "`inventory_id`, `material_id`", "`inventory_id`, `material_id`", ct);
                await AddWorkshopMovementLinkAsync(db, server, "mat_mov_compra_fk", "compra_oficina_entrada",
                    "`purchase_receipt_id`", "`id`", ct);
                await CreateTablesAsync(db, server, ["selo_extintor"], ct);
                await CreateTablesAsync(db, server, ["despesa_recorrente_oficina", "conta_pagar", "conta_pagar_parcela", "conta_pagar_pagamento"], ct);
                await UpgradeWorkshopReceivablesAsync(db, server, ct);
                await CreateTablesAsync(db, server, ["caixa_lancamento", "caixa_fechamento"], ct);
            }
            if (workshop && version < 27)
            {
                await AddUniqueKeyAsync(db, server, "material_oficina_movimento", "mat_mov_balcao_escopo", "`company_id`, `branch_id`, `material_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["servico_catalogo_oficina", "balcao_venda", "balcao_venda_item"], ct);
            }
            if (workshop && version < 28)
                await CreateTablesAsync(db, server, ["fiscal_rascunho", "fiscal_tentativa"], ct);
            if (workshop && version < 29)
            {
                await AddColumnAsync(db, server, "ordem", "requires_workshop_quote", "TINYINT(1) NOT NULL DEFAULT 0", ct);
                await CreateTablesAsync(db, server, ["servico_catalogo_oficina", "orcamento_oficina", "orcamento_oficina_item"], ct);
            }
            await CreateTablesAsync(db, server, ["integracao", "integracao_verificacao", "integracao_tentativa"], ct);
            if (water && version < 34) await CreateTablesAsync(db, server, ["marca_documento_revisao"], ct);
            if (water && version < 14)
            {
                await AddUniqueKeyAsync(db, server, "estoque", "estoque_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["preco_entrega"], ct);
            }
            if (water && version < 15)
            {
                await CreateTablesAsync(db, server, ["fornecedor_entrega", "compra_entrega", "movimento_entrega"], ct);
                await AddWaterOpeningBalancesAsync(db, server, ct);
            }
            if (water && version < 16)
                await CreateTablesAsync(db, server, ["vasilhame_tipo", "vasilhame_produto", "vasilhame_comodato", "vasilhame_movimento"], ct);
            if (water && version < 17)
                await CreateTablesAsync(db, server, ["contrato_fornecimento", "contrato_fornecimento_ordem"], ct);
            if (water && version < 18)
                await CreateTablesAsync(db, server, ["conta_receber", "conta_receber_parcela", "conta_receber_baixa", "conta_pagar",
                    "conta_pagar_parcela", "conta_pagar_pagamento", "caixa_lancamento", "caixa_fechamento"], ct);
            if (water && version < 19)
            {
                await AddUniqueKeyAsync(db, server, "movimento_entrega", "movimento_entrega_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["balcao_venda"], ct);
            }
            if (water && version < 20)
            {
                await AddUniqueKeyAsync(db, server, "cliente_endereco", "endereco_cliente_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["pedido_publico_link", "pedido_publico_produto", "pedido_publico_solicitacao"], ct);
            }
            if (water && version < 21) await CreateTablesAsync(db, server, ["rota_entrega", "rota_entrega_parada"], ct);
            if (water && version < 22) await CreateTablesAsync(db, server, ["rota_entrega_fechamento"], ct);
            if (water && version < 32)
            {
                await AddUniqueKeyAsync(db, server, "rota_entrega_parada", "rota_entrega_parada_ordem_uk", "`company_id`, `branch_id`, `order_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["anexo_pedido"], ct);
            }
            if (water && version < 33)
            {
                await AddColumnAsync(db, server, "unidade", "workshop_quote_validity_days", "INT NULL", ct);
                await AddColumnAsync(db, server, "unidade", "workshop_receipt_footer", "VARCHAR(180) NULL", ct);
                await AddColumnAsync(db, server, "unidade", "workshop_bank_deposit", "VARCHAR(180) NULL", ct);
                await AddColumnAsync(db, server, "unidade", "workshop_notice_whats_app", "VARCHAR(15) NULL", ct);
                await AddColumnAsync(db, server, "unidade", "workshop_quote_email", "VARCHAR(254) NULL", ct);
                await AddColumnAsync(db, server, "balcao_venda", "receipt_footer", "VARCHAR(180) NULL", ct);
                await AddColumnAsync(db, server, "conta_receber_baixa", "receipt_footer", "VARCHAR(180) NULL", ct);
                await CreateTablesAsync(db, server, ["contrato_fornecimento_orcamento"], ct);
            }
            if (water && version < 34) await UpgradeWaterDocumentBrandAsync(db, server, ct);
            if (water && version < 35)
            {
                const string supplier = "fornecedor_entrega";
                await AddColumnAsync(db, server, supplier, "tax_id", "VARCHAR(14) NULL", ct);
                await AddColumnAsync(db, server, supplier, "whats_app", "VARCHAR(16) NULL", ct);
                await AddColumnAsync(db, server, supplier, "business_area", "VARCHAR(150) NULL", ct);
                await AddRecordNumberAsync(db, server, supplier, ct);
            }
            if (water && version < 36) await CreateTablesAsync(db, server, [WorkshopEmployee.WaterTable], ct);
            if (water && version < 29) await CreateTablesAsync(db, server, ["documento_envio"], ct);
            if (water && version < 37) await UpgradeWaterOrderAgendaAsync(db, server, ct);
            if (water && version < 38) await CreateTablesAsync(db, server, ["assinatura_tonni_oferta", "assinatura_tonni_fatura"], ct);
            if (water && version < 39) await CreateTablesAsync(db, server, ["custo_entrada_entrega"], ct);
            if (water && version < 30)
            {
                const string stop = "rota_entrega_parada";
                await AddColumnAsync(db, server, stop, "failed_at", "DATETIME(6) NULL", ct);
                await AddColumnAsync(db, server, stop, "failure_operation", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, stop, "failure_actor_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, stop, "failure_author", "VARCHAR(180) NULL", ct);
                await AddColumnAsync(db, server, stop, "failure_reason", "VARCHAR(300) NULL", ct);
                await AddUniqueKeyAsync(db, server, stop, "rota_entrega_falha_uk", "`company_id`, `branch_id`, `failure_operation`", ct);
                await EnsureConstraintAsync(server, db.Table(stop), db.Table("rota_entrega_falha_ck"), $"CHECK ({WaterDeliveryRouteModel.FailureCheck})", ct);
            }
            if (water && version < 23)
            {
                await AddColumnAsync(db, server, "contrato_fornecimento", "billing_from", "DATE NULL", ct);
                await AddColumnAsync(db, server, "contrato_fornecimento", "billing_owner_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "contrato_fornecimento", "billing_job_id", "CHAR(36) NULL", ct);
                await CreateTablesAsync(db, server, ["contrato_fornecimento_cobranca"], ct);
            }
            if (water && version < 24)
            {
                await AddUniqueKeyAsync(db, server, "balcao_venda", "balcao_venda_escopo_unico", "`company_id`, `branch_id`, `id`", ct);
                await CreateTablesAsync(db, server, ["fiscal_rascunho", "fiscal_tentativa"], ct);
            }
            if (workshop && version < 30 || water && version < 25)
                await CreateTablesAsync(db, server, ["fiscal_emitente", "nfse_envio"], ct);
            if (workshop && version < 31 || water && version < 26)
                await CreateTablesAsync(db, server, ["nfe_envio"], ct);
            if (workshop && version < 32)
            {
                await AddUniqueKeyAsync(db, server, "ordem_documento", "ordem_documento_ordem_uk", "`company_id`,`branch_id`,`order_id`,`id`", ct);
                await CreateTablesAsync(db, server, ["certificado_link"], ct);
            }
            if (workshop && version < 33)
            {
                await AddUniqueKeyAsync(db, server, "certificado_link", "certificado_link_escopo_uk", "`company_id`,`branch_id`,`id`", ct);
                await CreateTablesAsync(db, server, ["certificado_envio"], ct);
            }
            if (workshop && version < 34)
            {
                await AddColumnAsync(db, server, "certificado_envio", "channel", "VARCHAR(12) NOT NULL DEFAULT 'E-mail'", ct);
                await AddColumnAsync(db, server, "certificado_envio", "protected_phone", "VARCHAR(500) NOT NULL DEFAULT ''", ct);
            }
            if (workshop && version < 35) await CreateTablesAsync(db, server, ["ficha_extintor"], ct);
            if (workshop && version < 38)
            {
                await AddColumnAsync(db, server, "material_oficina", "brand", "VARCHAR(100) NULL", ct);
                await AddIndexAsync(db, server, "material_oficina", "mat_marca_idx", "`company_id`, `branch_id`, `active`, `brand`", ct, unique: false);
                await AddColumnAsync(db, server, "inventario_oficina", "category_filter", "VARCHAR(30) NULL", ct);
                await AddColumnAsync(db, server, "inventario_oficina", "brand_filter", "VARCHAR(100) NULL", ct);
                await AddColumnAsync(db, server, "inventario_oficina_item", "brand", "VARCHAR(100) NULL", ct);
            }
            if (workshop && version < 36)
            {
                await AddColumnAsync(db, server, "ficha_extintor", "fire_class", "VARCHAR(60) NULL", ct);
                await AddColumnAsync(db, server, "ficha_extintor", "seal_number", "VARCHAR(60) NULL", ct);
            }
            if (water && version < 27) await CreateTablesAsync(db, server, ["perfil_produto_entrega"], ct);
            if (water && version < 28 || workshop && version < 37)
                await CreateTablesAsync(db, server, ["pix_configuracao", "pix_cobranca"], ct);
            if (water && version < 31 || workshop && version < 39)
                await CreateTablesAsync(db, server, ["regua_receber", "regua_receber_envio"], ct);
            if (workshop && version < 40)
            {
                await AddColumnAsync(db, server, "material_oficina", "stock_value", "DECIMAL(20,2) NULL", ct);
                await AddColumnAsync(db, server, "material_oficina_movimento", "unit_cost", "DECIMAL(19,4) NULL", ct);
                await AddColumnAsync(db, server, "material_oficina_movimento", "cost_amount", "DECIMAL(20,2) NULL", ct);
            }
            if (workshop && version < 41)
            {
                await AddColumnAsync(db, server, "unidade", "workshop_quote_validity_days", "INT NULL", ct);
                await AddColumnAsync(db, server, "unidade", "workshop_receipt_footer", "VARCHAR(180) NULL", ct);
                await AddColumnAsync(db, server, "balcao_venda", "receipt_footer", "VARCHAR(180) NULL", ct);
            }
            if (workshop && version < 42)
            {
                await AddColumnAsync(db, server, "unidade", "workshop_bank_deposit", "VARCHAR(180) NULL", ct);
                await AddColumnAsync(db, server, "unidade", "workshop_notice_whats_app", "VARCHAR(15) NULL", ct);
                await AddColumnAsync(db, server, "unidade", "workshop_quote_email", "VARCHAR(254) NULL", ct);
                await AddColumnAsync(db, server, "orcamento_oficina", "contact_email", "VARCHAR(254) NULL", ct);
            }
            if (workshop && version < 43)
            {
                const string catalog = "servico_catalogo_oficina";
                await CreateTablesAsync(db, server, [catalog], ct);
                foreach (var (table, key) in new[] { ("balcao_venda_item", "balcao_item_servico_catalogo_fk"), ("orcamento_oficina_item", "orc_item_servico_catalogo_fk") })
                {
                    await AddColumnAsync(db, server, table, "catalog_service_id", "CHAR(36) NULL", ct);
                    await AddColumnAsync(db, server, table, "catalog_name", "VARCHAR(150) NULL", ct);
                    await AddColumnAsync(db, server, table, "catalog_tax_code", "VARCHAR(6) NULL", ct);
                    await AddColumnAsync(db, server, table, "catalog_iss_rate", "DECIMAL(5,2) NULL", ct);
                    await AddScopedForeignKeyAsync(db, server, table, key, catalog, "`catalog_service_id`", "`id`", ct);
                }
            }
            if (workshop && version < 44)
            {
                await AddColumnAsync(db, server, "material_oficina", "sale_price", "DECIMAL(14,2) NULL", ct);
                await AddColumnAsync(db, server, "material_oficina", "purchase_price", "DECIMAL(13,4) NULL", ct);
            }
            if (workshop && version < 45)
                await CreateTablesAsync(db, server, ["nfe_importacao_oficina"], ct);
            if (workshop && version < 46)
            {
                await CreateTablesAsync(db, server, ["transportadora_oficina"], ct);
                await AddColumnAsync(db, server, "rota_coleta", "carrier_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "rota_coleta", "carrier_name", "VARCHAR(150) NULL", ct);
                await AddColumnAsync(db, server, "rota_coleta", "carrier_phone", "VARCHAR(30) NULL", ct);
                await AddScopedForeignKeyAsync(db, server, "rota_coleta", "rota_transportadora_escopo_fk", "transportadora_oficina", "`carrier_id`", "`id`", ct);
            }
            if (workshop && version < 47)
            {
                await CreateTablesAsync(db, server, ["despesa_recorrente_oficina"], ct);
                await AddColumnAsync(db, server, "conta_pagar", "expense_category", "VARCHAR(80) NULL", ct);
                await AddColumnAsync(db, server, "conta_pagar", "expense_plan_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "conta_pagar", "expense_due_on", "DATE NULL", ct);
                await AddIndexAsync(db, server, "conta_pagar", "despesa_recorrente_vencimento_unico",
                    "`company_id`, `branch_id`, `expense_plan_id`, `expense_due_on`", ct, unique: true);
                await AddScopedForeignKeyAsync(db, server, "conta_pagar", "conta_despesa_recorrente_fk", "despesa_recorrente_oficina", "`expense_plan_id`", "`id`", ct);
            }
            if (workshop && version < 48)
                await CreateTablesAsync(db, server, ["nfe_inutilizacao"], ct);
            if (workshop && version < 49)
                await CreateTablesAsync(db, server, ["modelo_acesso", "convite_modelo_acesso"], ct);
            if (workshop && version < 50)
                await CreateTablesAsync(db, server, ["funcionario_oficina"], ct);
            if (workshop && version < 51)
                await CreateTablesAsync(db, server, ["tentativa_agenda_oficina"], ct);
            if (workshop && version < 52)
                await CreateTablesAsync(db, server, ["anexo_oficina"], ct);
            if (workshop && version < 53)
                await CreateTablesAsync(db, server, ["agenda_os_envio"], ct);
            if (workshop && version < 54)
                await CreateTablesAsync(db, server, ["grupo_agenda_oficina", "visita_agenda_oficina"], ct);
            if (workshop && version < 55)
                await CreateTablesAsync(db, server, ["plano_recarga_envio"], ct);
            if (workshop && version < 56)
                await CreateTablesAsync(db, server, ["assinatura_tonni_oferta", "assinatura_tonni_fatura"], ct);
            if (workshop && version < 57)
            {
                await CreateTablesAsync(db, server, ["abertura_oficina"], ct);
                await ExecuteAsync(server, $"ALTER TABLE `{db.Table("rota_coleta_parada")}` MODIFY COLUMN `address` VARCHAR(600) NOT NULL", ct);
            }
            if (workshop && version < 58)
                await CreateTablesAsync(db, server, ["marca_documentos_oficina"], ct);
            if (workshop && version < 59)
            {
                await CreateTablesAsync(db, server, ["auxiliar_oficina"], ct);
                await AddColumnAsync(db, server, "material_oficina", "product_type", "VARCHAR(80) NULL", ct);
                await AddColumnAsync(db, server, "funcionario_oficina", "seller", "TINYINT(1) NOT NULL DEFAULT 0", ct);
            }
            if (pestControl && version < 30)
                await CreateTablesAsync(db, server, ["captacao_formulario", "captacao_solicitacao"], ct);
            if (pestControl && version < 31)
                await UpgradePestIntakeSourceAsync(db, server, ct);
            if (pestControl && version < 32)
                await AddColumnAsync(db, server, "unidade", "pest_issuer_json", "JSON NULL", ct);
            if (pestControl && version < 33)
                await AddColumnAsync(db, server, "manejo_orcamento", "estimated_cost", "DECIMAL(13,2) NULL", ct);
            if (pestControl && version < 34)
                await CreateTablesAsync(db, server, ["manejo_posicao_caixa"], ct);
            if (pestControl && version < 35)
                await CreateTablesAsync(db, server, ["manejo_recorrencia_encerramento"], ct);
            if (pestControl && version < 37)
            {
                const string expense = "manejo_despesa";
                await AddColumnAsync(db, server, expense, "supplier_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, expense, "category_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, expense, "category_name", "VARCHAR(80) NULL", ct);
                await AddIndexAsync(db, server, expense, "manejo_despesa_fornecedor_idx", "`company_id`, `branch_id`, `supplier_id`", ct, unique: false);
                await AddIndexAsync(db, server, expense, "manejo_despesa_categoria_idx", "`company_id`, `branch_id`, `category_id`", ct, unique: false);
                await AddScopedForeignKeyAsync(db, server, expense, "manejo_despesa_fornecedor_fk", "manejo_fornecedor",
                    "`supplier_id`", "`id`", ct);
                await AddScopedForeignKeyAsync(db, server, expense, "manejo_despesa_categoria_fk", "manejo_categoria_financeira",
                    "`category_id`", "`id`", ct);
            }
            if (version < supportOpeningVersion)
            {
                await AddColumnAsync(db, server, "chamado", "opening_operation_id", "CHAR(36) NULL", ct);
                await AddColumnAsync(db, server, "chamado", "opening_hash", "VARCHAR(64) NULL", ct);
                await AddUniqueKeyAsync(db, server, "chamado", "chamado_abertura_unica",
                    "`company_id`, `branch_id`, `author_id`, `opening_operation_id`", ct);
            }
        }
        else
        {
            if (found is null)
            {
                await using var inspect = new MySqlCommand("SELECT count(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND LEFT(table_name, @length) = @prefix", server);
                inspect.Parameters.AddWithValue("@length", product.TablePrefix.Length);
                inspect.Parameters.AddWithValue("@prefix", product.TablePrefix);
                if (Convert.ToInt32(await inspect.ExecuteScalarAsync(ct)) != 0)
                    throw new InvalidOperationException($"Esquema parcial de {product.Slug}. Confira as tabelas antes de reaplicar a criação.");
                await using var begin = new MySqlCommand("INSERT INTO tonni_schema (segment,version) VALUES (@segment,0)", server);
                begin.Parameters.AddWithValue("@segment", product.Slug);
                await begin.ExecuteNonQueryAsync(ct);
            }
            var model = db.GetService<IDesignTimeModel>().Model;
            var operations = db.GetService<IMigrationsModelDiffer>().GetDifferences(null, model.GetRelationalModel());
            var generator = db.GetService<IMigrationsSqlGenerator>();
            foreach (var operation in operations)
            {
                if (found is not null && await SchemaOperationExistsAsync(server, operation, ct)) continue;
                foreach (var command in generator.Generate([operation], model))
                    await ExecuteAsync(server, command.CommandText, ct);
            }
        }
        if (solar) await SolarCompanyPurgeSchema.InstallAsync(db, server, ct);
        await using var mark = new MySqlCommand("UPDATE tonni_schema SET version = @version WHERE segment = @segment", server);
        mark.Parameters.AddWithValue("@segment", product.Slug);
        mark.Parameters.AddWithValue("@version", currentVersion);
        await mark.ExecuteNonQueryAsync(ct);
    }

    private static async Task UpgradeSolarPixAsync(TonniDb db, MySqlConnection server, CancellationToken ct)
    {
        const string suffix = "plano_solar_fatura";
        await AddColumnAsync(db, server, suffix, "pix_transaction_id", "VARCHAR(25) COLLATE utf8mb4_bin NULL", ct);
        await AddColumnAsync(db, server, suffix, "pix_checked_at", "DATETIME(6) NULL", ct);
        await AddColumnAsync(db, server, suffix, "pix_review", "VARCHAR(48) NULL", ct);
        await AddColumnAsync(db, server, suffix, "pix_received_at", "DATETIME(6) NULL", ct);
        var table = db.Table(suffix);
        await ExecuteAsync(server, $"""
            UPDATE `{table}` f JOIN (
                SELECT CONCAT('FS', UPPER(LEFT(REPLACE(id, '-', ''), 23))) AS txid, MIN(id) AS invoice_id
                FROM `{table}` WHERE protected_pix_key IS NOT NULL
                GROUP BY txid HAVING COUNT(*) = 1
            ) previous ON f.id = previous.invoice_id
            SET f.pix_transaction_id = previous.txid
            WHERE f.pix_transaction_id IS NULL
            """, ct);
        await AddIndexAsync(db, server, suffix, "plano_solar_fatura_pix_txid_idx", "`pix_transaction_id`", ct, unique: true);
        await AddIndexAsync(db, server, suffix, "plano_solar_fatura_pix_checagem_idx", "`confirmed_at`, `pix_review`, `pix_checked_at`", ct, unique: false);
    }

    private static async Task UpgradeSolarCompanyPurgeAsync(TonniDb db, MySqlConnection server, CancellationToken ct)
    {
        await AddIndexAsync(db, server, "empresa", "empresa_encerramento_idx", "`solar_closed_at`", ct, unique: false);
        await AddColumnAsync(db, server, "fila_acesso", "company_id", "CHAR(36) NULL", ct);
        var table = db.Table("fila_acesso");
        var key = db.Table("fila_acesso_empresa_fk");
        await using var check = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS
            WHERE constraint_schema = DATABASE() AND table_name = @table AND constraint_name = @key
            """, server);
        check.Parameters.AddWithValue("@table", table);
        check.Parameters.AddWithValue("@key", key);
        if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) == 0)
            await ExecuteAsync(server, $"ALTER TABLE `{table}` ADD CONSTRAINT `{key}` FOREIGN KEY (company_id) REFERENCES `{db.Table("empresa")}` (id)", ct);
        await CreateTablesAsync(db, server, ["empresa_exclusao_solar"], ct);
    }

    private static async Task AddRecordNumberAsync(TonniDb db, MySqlConnection connection, string suffix, CancellationToken ct)
    {
        var table = db.Table(suffix);
        await using var column = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.columns
            WHERE table_schema = DATABASE() AND table_name = @table
              AND column_name = 'sequence_number' AND extra = 'auto_increment'
            """, connection);
        column.Parameters.AddWithValue("@table", table);
        if (Convert.ToInt32(await column.ExecuteScalarAsync(ct)) == 0)
            await ExecuteAsync(connection, $"""
                ALTER TABLE `{table}`
                ADD COLUMN sequence_number SMALLINT UNSIGNED NOT NULL AUTO_INCREMENT,
                ADD UNIQUE INDEX `{table}_numero_unico` (sequence_number)
                """, ct);
    }

    private static async Task UpgradeWaterDocumentBrandAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        const string revisions = "marca_documento_revisao";
        foreach (var document in new[] { "ordem", "balcao_venda", "conta_receber_baixa", "caixa_fechamento",
                     "rota_entrega_fechamento", "contrato_fornecimento", "vasilhame_comodato" })
        {
            await AddColumnAsync(db, connection, document, "water_brand_version", "INT NULL", ct);
            await EnsureConstraintAsync(connection, db.Table(document), db.Table(document + "_marca_doc_fk"), $"""
                FOREIGN KEY (`company_id`, `water_brand_version`) REFERENCES `{db.Table(revisions)}` (`company_id`, `version`) ON DELETE RESTRICT
                """, ct);
        }
    }

    private static Task AddDocumentEventScopeAsync(TonniDb db, MySqlConnection connection, CancellationToken ct) =>
        AddUniqueKeyAsync(db, connection, "ordem_evento", "ordem_evento_escopo_unico", "`company_id`, `branch_id`, `order_id`, `id`", ct);

    private static async Task UpgradeRentalAssetCategoriesAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        const string category = "categoria_acervo";
        const string profile = "perfil_acervo_locacao";
        await CreateTablesAsync(db, connection, [category], ct);
        await AddColumnAsync(db, connection, profile, "asset_category_id", "CHAR(36) NULL", ct);
        await AddScopedForeignKeyAsync(db, connection, profile, "acervo_categoria_fk", category, "`asset_category_id`", "`id`", ct);
        await ExecuteAsync(connection, $"""
            INSERT INTO `{db.Table(category)}` (`id`, `company_id`, `branch_id`, `name`, `description`, `active`, `version`)
            SELECT UUID(), p.company_id, p.branch_id, MIN(TRIM(p.category)), '', 1, 1
            FROM `{db.Table(profile)}` p
            WHERE p.asset_category_id IS NULL AND TRIM(p.category) <> '' AND NOT EXISTS (
                SELECT 1 FROM `{db.Table(category)}` c
                WHERE c.company_id=p.company_id AND c.branch_id=p.branch_id AND c.name=TRIM(p.category)
            )
            GROUP BY p.company_id, p.branch_id, TRIM(p.category);
            UPDATE `{db.Table(profile)}` p JOIN `{db.Table(category)}` c
              ON c.company_id=p.company_id AND c.branch_id=p.branch_id AND c.name=TRIM(p.category)
            SET p.asset_category_id=c.id WHERE p.asset_category_id IS NULL;
            """, ct);
    }

    private static Task AddWaterOpeningBalancesAsync(TonniDb db, MySqlConnection connection, CancellationToken ct) =>
        ExecuteAsync(connection, $"""
            INSERT INTO `{db.Table("movimento_entrega")}`
                (id, company_id, branch_id, product_id, kind, quantity, delta, `before`, `after`, note, day, recorded)
            SELECT UUID(), s.company_id, s.branch_id, s.id, 'Saldo inicial', s.balance, s.balance, 0, s.balance,
                'Saldo disponível na migração', DATE(UTC_TIMESTAMP() - INTERVAL 3 HOUR), UTC_TIMESTAMP(6)
            FROM `{db.Table("estoque")}` AS s
            WHERE NOT EXISTS (SELECT 1 FROM `{db.Table("movimento_entrega")}` AS m WHERE m.product_id = s.id)
            """, ct);

    private static async Task UpgradeClimateCommunicationAlarmsAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        const string rules = "regra_alarme_clima";
        const string alarms = "alarme_clima";
        var table = db.Table(alarms);
        var reading = db.Table("leitura_sensor_clima");
        await AddColumnAsync(db, connection, rules, "monitor_owner_id", "CHAR(36) NULL", ct);
        await AddColumnAsync(db, connection, rules, "monitor_from", "DATETIME(6) NULL", ct);
        await AddColumnAsync(db, connection, "conexao_sitrad_clima", "last_contact_at", "DATETIME(6) NULL", ct);
        await EnsureConstraintAsync(connection, db.Table(rules), db.Table("regra_alarme_automacao_fk"),
            $"FOREIGN KEY (`monitor_owner_id`) REFERENCES `{db.Table("usuario")}` (`id`) ON DELETE RESTRICT", ct);
        await AddIndexAsync(db, connection, rules, "regra_alarme_cenario", "`scenario`,`active`", ct, unique: false);
        await using var previous = new MySqlCommand("""
            SELECT CONSTRAINT_NAME FROM information_schema.KEY_COLUMN_USAGE
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND COLUMN_NAME = 'reading_id'
                AND REFERENCED_TABLE_NAME = @reading
            """, connection);
        previous.Parameters.AddWithValue("@table", table);
        previous.Parameters.AddWithValue("@reading", reading);
        var name = await previous.ExecuteScalarAsync(ct) as string;
        var key = db.Table("alarme_clima_leitura_fk");
        if (name == key) return;
        var drop = name is not null ? $"DROP FOREIGN KEY `{name.Replace("`", "``")}`," : "";
        await ExecuteAsync(connection, $"""
            ALTER TABLE `{table}` {drop}
                MODIFY COLUMN `reading_id` CHAR(36) NULL,
                MODIFY COLUMN `temperature` DECIMAL(8,3) NULL,
                ADD CONSTRAINT `{key}` FOREIGN KEY (`company_id`,`branch_id`,`reading_id`)
                    REFERENCES `{reading}` (`company_id`,`branch_id`,`id`) ON DELETE RESTRICT
            """, ct);
    }

    private static async Task AllowUnassignedSecurityVisitsAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        var table = db.Table("visita_agendada");
        var account = db.Table("usuario");
        await using var required = new MySqlCommand("""
            SELECT IS_NULLABLE FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND COLUMN_NAME = 'technician_id'
            """, connection);
        required.Parameters.AddWithValue("@table", table);
        if (await required.ExecuteScalarAsync(ct) is not "NO") return;

        var previousKey = $"FK_{table}_{account}_technician_id";
        var key = db.Table("visita_tecnico_fk");
        await ExecuteAsync(connection, $"""
            ALTER TABLE `{table}` DROP FOREIGN KEY `{previousKey}`,
                MODIFY COLUMN `technician_id` CHAR(36) NULL,
                ADD CONSTRAINT `{key}` FOREIGN KEY (`technician_id`) REFERENCES `{account}` (`id`) ON DELETE RESTRICT
            """, ct);
    }

    private static async Task UpgradePestIntakeSourceAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        const string source = "captacao_solicitacao";
        const string target = "captacao_formulario";
        var table = db.Table(source);
        await AddColumnAsync(db, connection, source, "external_message_key", "VARCHAR(64) NULL", ct);
        await AddColumnAsync(db, connection, source, "whats_app_user_id", "VARCHAR(64) NULL", ct);
        await using var nullable = new MySqlCommand("""
            SELECT IS_NULLABLE FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND COLUMN_NAME = 'form_id'
            """, connection);
        nullable.Parameters.AddWithValue("@table", table);
        if (await nullable.ExecuteScalarAsync(ct) is "NO")
        {
            await using var find = new MySqlCommand("""
                SELECT CONSTRAINT_NAME FROM information_schema.KEY_COLUMN_USAGE
                WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = @table AND COLUMN_NAME = 'form_id'
                    AND REFERENCED_TABLE_NAME = @principal
                """, connection);
            find.Parameters.AddWithValue("@table", table);
            find.Parameters.AddWithValue("@principal", db.Table(target));
            var drop = await find.ExecuteScalarAsync(ct) is string previous ? $"DROP FOREIGN KEY `{previous.Replace("`", "``")}`," : "";
            await ExecuteAsync(connection, $"ALTER TABLE `{table}` {drop} MODIFY COLUMN `form_id` CHAR(36) NULL", ct);
        }
        await AddScopedForeignKeyAsync(db, connection, source, "captacao_formulario_fk", target, "`form_id`", "`id`", ct);
        await AddUniqueKeyAsync(db, connection, source, "captacao_mensagem_uk", "`external_message_key`", ct);
        await EnsureConstraintAsync(connection, table, db.Table("captacao_origem_ck"),
            "CHECK ((form_id IS NULL) <> (external_message_key IS NULL))", ct);
    }

    private static async Task UpgradeSstProgramScopeAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        const string source = "programa_risco";
        var table = db.Table(source);
        var groupKey = db.Table("pgr_grupo_fk");
        await AddColumnAsync(db, connection, source, "external_environment_id", "CHAR(36) NULL", ct);
        await using var nullable = new MySqlCommand("""
            SELECT IS_NULLABLE FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND COLUMN_NAME = 'group_id'
            """, connection);
        nullable.Parameters.AddWithValue("@table", table);
        if (await nullable.ExecuteScalarAsync(ct) is "NO")
        {
            await using var find = new MySqlCommand("""
                SELECT CONSTRAINT_NAME FROM information_schema.KEY_COLUMN_USAGE
                WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = @table AND COLUMN_NAME = 'group_id'
                    AND REFERENCED_TABLE_NAME = @parent
                """, connection);
            find.Parameters.AddWithValue("@table", table);
            find.Parameters.AddWithValue("@parent", db.Table("grupo_exposicao"));
            var drop = await find.ExecuteScalarAsync(ct) is string previous ? $"DROP FOREIGN KEY `{previous.Replace("`", "``")}`," : "";
            await ExecuteAsync(connection, $"""
                ALTER TABLE `{table}` {drop} MODIFY COLUMN `group_id` CHAR(36) NULL,
                  ADD CONSTRAINT `{groupKey}` FOREIGN KEY (`company_id`, `branch_id`, `establishment_id`, `group_id`)
                  REFERENCES `{db.Table("grupo_exposicao")}` (`company_id`, `branch_id`, `establishment_id`, `id`) ON DELETE RESTRICT
                """, ct);
        }
        await AddScopedForeignKeyAsync(db, connection, source, "pgr_estabelecimento_fk", "estabelecimento", "`establishment_id`", "`id`", ct);
        await AddScopedForeignKeyAsync(db, connection, source, "pgr_ambiente_externo_fk", "ambiente_externo",
            "`establishment_id`, `external_environment_id`", "`establishment_id`, `id`", ct);
        await EnsureConstraintAsync(connection, table, db.Table("pgr_recorte_ck"), "CHECK (group_id IS NULL OR external_environment_id IS NULL)", ct);
    }

    private static async Task UpgradeSstActionOriginAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        var table = db.Table("acao_preventiva");
        var risks = db.Table("risco_ocupacional");
        await using var nullable = new MySqlCommand("""
            SELECT IS_NULLABLE FROM information_schema.columns
            WHERE table_schema = DATABASE() AND table_name = @table AND column_name = 'risk_id'
            """, connection);
        nullable.Parameters.AddWithValue("@table", table);
        if (await nullable.ExecuteScalarAsync(ct) is not string existing) return;
        await AddColumnAsync(db, connection, "acao_preventiva", "inspection_id", "CHAR(36) NULL", ct);
        await AddColumnAsync(db, connection, "acao_preventiva", "accident_id", "CHAR(36) NULL", ct);
        if (existing == "NO")
        {
            await using var find = new MySqlCommand("""
                SELECT CONSTRAINT_NAME FROM information_schema.REFERENTIAL_CONSTRAINTS
                WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = @table AND REFERENCED_TABLE_NAME = @risks
                """, connection);
            find.Parameters.AddWithValue("@table", table);
            find.Parameters.AddWithValue("@risks", risks);
            var drop = await find.ExecuteScalarAsync(ct) is string old ? $"DROP FOREIGN KEY `{old.Replace("`", "``")}`," : "";
            await ExecuteAsync(connection, $"""
                ALTER TABLE `{table}` {drop} MODIFY COLUMN `group_id` CHAR(36) NULL, MODIFY COLUMN `risk_id` CHAR(36) NULL,
                    ADD CONSTRAINT `{db.Table("acao_risco_fk")}` FOREIGN KEY (`company_id`, `branch_id`, `establishment_id`, `group_id`, `risk_id`)
                        REFERENCES `{risks}` (`company_id`, `branch_id`, `establishment_id`, `group_id`, `id`) ON DELETE RESTRICT
                """, ct);
        }
        var inspectionKey = db.Table("acao_inspecao_fk");
        var accidentKey = db.Table("acao_acidente_fk");
        var oldCheck = db.Table("acao_origem_ck");
        var check = db.Table("acao_origem_v17_ck");
        if (await HasConstraintAsync(oldCheck)) await ExecuteAsync(connection, $"ALTER TABLE `{table}` DROP CHECK `{oldCheck}`", ct);
        foreach (var (name, definition) in new (string, string)[]
        {
            (inspectionKey, $"FOREIGN KEY (`company_id`, `branch_id`, `establishment_id`, `inspection_id`) REFERENCES `{db.Table("inspecao")}` (`company_id`, `branch_id`, `establishment_id`, `id`) ON DELETE RESTRICT"),
            (accidentKey, $"FOREIGN KEY (`company_id`, `branch_id`, `establishment_id`, `accident_id`) REFERENCES `{db.Table("acidente")}` (`company_id`, `branch_id`, `establishment_id`, `id`) ON DELETE RESTRICT"),
            (check, "CHECK ((risk_id IS NOT NULL AND group_id IS NOT NULL AND inspection_id IS NULL AND accident_id IS NULL) OR (risk_id IS NULL AND inspection_id IS NOT NULL AND accident_id IS NULL) OR (risk_id IS NULL AND inspection_id IS NULL AND accident_id IS NOT NULL))")
        })
            if (!await HasConstraintAsync(name)) await ExecuteAsync(connection, $"ALTER TABLE `{table}` ADD CONSTRAINT `{name}` {definition}", ct);

        async Task<bool> HasConstraintAsync(string name)
        {
            await using var constraint = new MySqlCommand("""
                SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS
                WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND CONSTRAINT_NAME = @name
                """, connection);
            constraint.Parameters.AddWithValue("@table", table);
            constraint.Parameters.AddWithValue("@name", name);
            return Convert.ToInt32(await constraint.ExecuteScalarAsync(ct)) > 0;
        }
    }

    private static async Task UpgradeWorkshopReceivablesAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        await CreateTablesAsync(db, connection, ["conta_receber", "conta_receber_parcela"], ct);
        var titles = db.Table("conta_receber");
        var parts = db.Table("conta_receber_parcela");
        var payments = db.Table("conta_receber_baixa");
        await ExecuteAsync(connection, $"""
            INSERT INTO `{parts}` (`company_id`, `branch_id`, `receivable_id`, `number`, `due_on`, `amount`, `received`)
            SELECT title.company_id, title.branch_id, title.id, 1, title.due_on, title.amount, title.received
            FROM `{titles}` title
            WHERE NOT EXISTS (SELECT 1 FROM `{parts}` part
                WHERE part.company_id = title.company_id AND part.branch_id = title.branch_id AND part.receivable_id = title.id)
            """, ct);
        await using var exists = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = @table
            """, connection);
        exists.Parameters.AddWithValue("@table", payments);
        if (Convert.ToInt32(await exists.ExecuteScalarAsync(ct)) == 0)
        {
            await CreateTablesAsync(db, connection, ["conta_receber_baixa"], ct);
            return;
        }

        await AddColumnAsync(db, connection, "conta_receber_baixa", "part_number", "INT NOT NULL DEFAULT 1", ct);
        var key = db.Table("cr_baixa_parcela_fk");
        await using var constraint = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.referential_constraints
            WHERE constraint_schema = DATABASE() AND table_name = @table AND constraint_name = @key
            """, connection);
        constraint.Parameters.AddWithValue("@table", payments);
        constraint.Parameters.AddWithValue("@key", key);
        if (Convert.ToInt32(await constraint.ExecuteScalarAsync(ct)) == 0)
            await ExecuteAsync(connection, $"""
                ALTER TABLE `{payments}` ADD CONSTRAINT `{key}` FOREIGN KEY (`company_id`, `branch_id`, `receivable_id`, `part_number`)
                    REFERENCES `{parts}` (`company_id`, `branch_id`, `receivable_id`, `number`) ON DELETE RESTRICT
                """, ct);
    }

    private static async Task AddWorkshopMovementColumnsAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        await using var table = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = @table
            """, connection);
        table.Parameters.AddWithValue("@table", db.Table("material_oficina_movimento"));
        if (Convert.ToInt32(await table.ExecuteScalarAsync(ct)) > 0)
        {
            await AddColumnAsync(db, connection, "material_oficina_movimento", "inventory_id", "CHAR(36) NULL", ct);
            await AddColumnAsync(db, connection, "material_oficina_movimento", "purchase_receipt_id", "CHAR(36) NULL", ct);
        }
    }

    private static async Task AddWorkshopMovementLinkAsync(TonniDb db, MySqlConnection connection, string constraint, string target,
        string dependentColumns, string principalColumns, CancellationToken ct)
        => await AddScopedForeignKeyAsync(db, connection, "material_oficina_movimento", constraint, target, dependentColumns, principalColumns, ct);

    private static async Task AddScopedForeignKeyAsync(TonniDb db, MySqlConnection connection, string source, string constraint, string target,
        string dependentColumns, string principalColumns, CancellationToken ct)
    {
        var key = db.Table(constraint);
        var table = db.Table(source);
        var principal = db.Table(target);
        await using var existing = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS
            WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = @table AND CONSTRAINT_NAME = @constraint
            """, connection);
        existing.Parameters.AddWithValue("@table", table);
        existing.Parameters.AddWithValue("@constraint", key);
        if (Convert.ToInt32(await existing.ExecuteScalarAsync(ct)) == 0)
            await ExecuteAsync(connection, $"""
                ALTER TABLE `{table}` ADD CONSTRAINT `{key}`
                FOREIGN KEY (`company_id`, `branch_id`, {dependentColumns})
                REFERENCES `{principal}` (`company_id`, `branch_id`, {principalColumns})
                """, ct);
    }

    private static async Task UpgradeWorkshopMovementLinksAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        var table = db.Table("material_oficina_movimento");
        await using var find = new MySqlCommand("""
            SELECT CONSTRAINT_NAME FROM information_schema.REFERENTIAL_CONSTRAINTS
            WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = @table AND REFERENCED_TABLE_NAME = @service
            """, connection);
        find.Parameters.AddWithValue("@table", table);
        find.Parameters.AddWithValue("@service", db.Table("servico_extintor"));
        if (await find.ExecuteScalarAsync(ct) is not string previous) return;
        var receipt = db.Table("recebimento_extintor");
        var events = db.Table("ordem_evento");
        await ExecuteAsync(connection, $"""
            ALTER TABLE `{table}`
              DROP FOREIGN KEY `{previous.Replace("`", "``")}`,
              ADD CONSTRAINT `{db.Table("mat_mov_extintor_fk")}` FOREIGN KEY (`company_id`, `branch_id`, `order_id`, `asset_id`)
                REFERENCES `{receipt}` (`company_id`, `branch_id`, `order_id`, `asset_id`),
              ADD CONSTRAINT `{db.Table("mat_mov_evento_fk")}` FOREIGN KEY (`company_id`, `branch_id`, `order_id`, `event_id`)
                REFERENCES `{events}` (`company_id`, `branch_id`, `order_id`, `id`)
            """, ct);
    }

    private static Task AddUniqueKeyAsync(TonniDb db, MySqlConnection connection, string suffix, string key, string columns, CancellationToken ct) =>
        AddIndexAsync(db, connection, suffix, key, columns, ct, unique: true);

    private static async Task AddIndexAsync(TonniDb db, MySqlConnection connection, string suffix, string key, string columns, CancellationToken ct, bool unique)
    {
        var table = db.Table(suffix);
        var index = db.Table(key);
        await using var check = new MySqlCommand("SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = @table AND index_name = @index", connection);
        check.Parameters.AddWithValue("@table", table);
        check.Parameters.AddWithValue("@index", index);
        if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) == 0)
            await ExecuteAsync(connection, $"ALTER TABLE `{table}` ADD {(unique ? "UNIQUE KEY" : "INDEX")} `{index}` ({columns})", ct);
    }

    private static async Task UpgradeSstProjectNegotiationsAsync(TonniDb db, MySqlConnection server, CancellationToken ct)
    {
        const string file = "contrato_projeto_arquivo";
        const string previousIndex = "IX_sst_contrato_projeto_arquivo_project_id_operation_id";
        await AddColumnAsync(db, server, "contrato_projeto", "negotiation_stage", "VARCHAR(24) NULL", ct);
        await AddColumnAsync(db, server, "contrato_projeto", "follow_up_on", "DATE NULL", ct);
        await AddColumnAsync(db, server, file, "media_type", "VARCHAR(40) NOT NULL DEFAULT 'application/pdf'", ct);
        await AddColumnAsync(db, server, file, "photo", "TINYINT(1) NOT NULL DEFAULT 0", ct);
        await AddUniqueKeyAsync(db, server, file, "contrato_arquivo_operacao_tipo", "`project_id`, `operation_id`, `photo`", ct);
        var table = db.Table(file);
        await using var check = new MySqlCommand("SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = @table AND index_name = @index", server);
        check.Parameters.AddWithValue("@table", table);
        check.Parameters.AddWithValue("@index", previousIndex);
        if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) > 0)
            await ExecuteAsync(server, $"ALTER TABLE `{table}` DROP INDEX `{previousIndex}`", ct);
        await CreateTablesAsync(db, server, ["contrato_negociacao"], ct);
    }

    private static async Task UpgradeClimateTeamModelsAsync(TonniDb db, MySqlConnection server, CancellationToken ct)
    {
        const string suffix = "vinculo";
        var memberships = db.Table(suffix);
        var models = db.Table("modelo_acesso_clima");
        var invites = db.Table("convite");
        var revisions = db.Table("convite_modelo_acesso_clima");
        var audits = db.Table("auditoria");
        await AddColumnAsync(db, server, suffix, "applied_access_model_id", "CHAR(36) NULL", ct);
        await AddColumnAsync(db, server, suffix, "applied_access_model_branch_id", "CHAR(36) NULL", ct);
        await AddColumnAsync(db, server, suffix, "applied_access_model_version", "INT NULL", ct);
        await AddIndexAsync(db, server, suffix, "vinculo_modelo_ativo_idx", "`company_id`, `branch_id`, `applied_access_model_id`, `active`", ct, unique: false);
        await EnsureConstraintAsync(server, memberships, db.Table("vinculo_modelo_acesso_fk"),
            $"FOREIGN KEY (`company_id`, `applied_access_model_branch_id`, `applied_access_model_id`) REFERENCES `{models}` (`company_id`, `branch_id`, `id`) ON DELETE RESTRICT", ct);
        await EnsureConstraintAsync(server, memberships, db.Table("vinculo_modelo_acesso_ck"), """
            CHECK ((applied_access_model_id IS NULL AND applied_access_model_branch_id IS NULL AND applied_access_model_version IS NULL)
                OR (applied_access_model_id IS NOT NULL AND applied_access_model_branch_id IS NOT NULL AND applied_access_model_version > 0
                    AND applied_access_model_version IS NOT NULL))
            """, ct);

        await ExecuteAsync(server, $"""
            UPDATE `{memberships}` v
            JOIN (
                SELECT a.company_id, a.branch_id, a.actor_id, MIN(i.id) AS invitation_id, MAX(a.created) AS accepted_at
                FROM `{audits}` a
                JOIN `{invites}` i ON i.company_id=a.company_id AND i.id=a.entity_id AND i.accepted IS NOT NULL
                JOIN `{revisions}` source ON source.company_id=i.company_id AND source.invitation_id=i.id
                WHERE a.action='permissao.aceitar_convite' AND a.result='permitido' AND a.actor_id IS NOT NULL
                GROUP BY a.company_id, a.branch_id, a.actor_id
                HAVING COUNT(*)=1
            ) origin ON origin.company_id=v.company_id AND origin.branch_id=v.branch_id AND origin.actor_id=v.account_id
            JOIN `{invites}` i ON i.company_id=origin.company_id AND i.id=origin.invitation_id
            JOIN `{revisions}` r ON r.company_id=i.company_id AND r.invitation_id=i.id
            SET v.applied_access_model_id=r.model_id, v.applied_access_model_branch_id=r.branch_id, v.applied_access_model_version=r.model_version
            WHERE v.applied_access_model_id IS NULL AND r.model_version > 0 AND v.role=i.role
                AND JSON_CONTAINS(v.permissions, i.permissions) AND JSON_CONTAINS(i.permissions, v.permissions)
                AND NOT EXISTS (
                    SELECT 1 FROM `{audits}` a
                    WHERE a.company_id=v.company_id AND a.branch_id=v.branch_id AND a.entity_id=v.id
                        AND a.created >= origin.accepted_at AND a.action IN ('permissao.alterar', 'permissao.revogar', 'permissao.modelo_aplicar')
                )
            """, ct);
    }

    private static async Task UpgradeClimateInvoiceDirectoryAsync(TonniDb db, MySqlConnection server, CancellationToken ct)
    {
        await AddColumnAsync(db, server, "nfse_envio", "invoice_number", "VARCHAR(13) NULL", ct);
        await AddColumnAsync(db, server, "nfse_envio", "invoice_issued_at", "DATETIME(6) NULL", ct);
        await AddColumnAsync(db, server, "nfse_envio", "invoice_net_total", "DECIMAL(17,2) NULL", ct);
        await AddIndexAsync(db, server, "nfse_envio", "nfse_carteira_emissao",
            "`company_id`,`branch_id`,`status`,`invoice_issued_at`", ct, unique: false);

        var authorized = db.NfseSubmissions.IgnoreQueryFilters().Where(row => row.Status == Tonni.Application.Nfse.Authorized && row.Invoice != null);
        const int batchSize = 25;
        for (var offset = 0; ; offset += batchSize)
        {
            var batch = await authorized.AsNoTracking().OrderBy(row => row.Id).Skip(offset).Take(batchSize)
                .Select(row => new { row.Id, row.CompanyId, row.BranchId, row.Version, row.AccessKey, row.DpsId, row.Invoice }).ToArrayAsync(ct);
            foreach (var row in batch)
            {
                if (Tonni.Application.NfseXml.ReadInvoiceMetadata(row.Invoice!, row.DpsId, row.AccessKey) is not { } metadata) continue;
                await authorized.Where(item => item.CompanyId == row.CompanyId && item.BranchId == row.BranchId && item.Id == row.Id && item.Version == row.Version)
                    .ExecuteUpdateAsync(update => update.SetProperty(item => item.InvoiceNumber, metadata.Number)
                        .SetProperty(item => item.InvoiceIssuedAt, metadata.IssuedAt).SetProperty(item => item.InvoiceNetTotal, metadata.NetTotal), ct);
            }
            if (batch.Length != batchSize) break;
        }
    }

    private static async Task UpgradeClimateModelReferencesAsync(TonniDb db, MySqlConnection server, CancellationToken ct)
    {
        const string table = "classificacao_modelo";
        const string model = "modelo_climatizacao";
        await CreateTablesAsync(db, server, ["plano_manutencao_clima", table], ct);
        await AddColumnAsync(db, server, model, "manufacturer_id", "CHAR(36) NULL", ct);
        await AddColumnAsync(db, server, model, "equipment_type_id", "CHAR(36) NULL", ct);
        var references = db.Table(table);
        var models = db.Table(model);
        var branch = db.Table("unidade");
        await using var defaults = new MySqlCommand($"""
            INSERT INTO `{references}` (id, company_id, branch_id, category, name, notes, active, version)
            SELECT UUID(), u.company_id, u.id, @category, @name, '', TRUE, 1 FROM `{branch}` u
            WHERE NOT EXISTS (SELECT 1 FROM `{references}` r WHERE r.company_id=u.company_id AND r.branch_id=u.id
                AND r.category=@category AND r.name=@name)
            """, server);
        defaults.Parameters.AddWithValue("@category", ClimateReference.EquipmentType);
        var name = defaults.Parameters.Add("@name", MySqlDbType.VarChar);
        foreach (var type in ClimateReference.DefaultTypes)
        {
            name.Value = type;
            await defaults.ExecuteNonQueryAsync(ct);
        }
        foreach (var (column, id, category, constraint) in new[]
        {
            ("manufacturer", "manufacturer_id", ClimateReference.Manufacturer, "modelo_fabricante_fk"),
            ("kind", "equipment_type_id", ClimateReference.EquipmentType, "modelo_tipo_fk")
        })
        {
            await using var fill = new MySqlCommand($"""
                INSERT INTO `{references}` (id, company_id, branch_id, category, name, notes, active, version)
                SELECT UUID(), m.company_id, m.branch_id, @category, MIN(m.`{column}`), '', TRUE, 1
                FROM `{models}` m
                WHERE m.`{id}` IS NULL AND m.`{column}` <> ''
                  AND NOT EXISTS (SELECT 1 FROM `{references}` r WHERE r.company_id=m.company_id AND r.branch_id=m.branch_id
                    AND r.category=@category AND r.name=m.`{column}`)
                GROUP BY m.company_id, m.branch_id, m.`{column}`
                """, server);
            fill.Parameters.AddWithValue("@category", category);
            await fill.ExecuteNonQueryAsync(ct);
            await using var link = new MySqlCommand($"""
                UPDATE `{models}` m JOIN `{references}` r ON r.company_id=m.company_id AND r.branch_id=m.branch_id
                    AND r.category=@category AND r.name=m.`{column}`
                SET m.`{id}`=r.id WHERE m.`{id}` IS NULL
                """, server);
            link.Parameters.AddWithValue("@category", category);
            await link.ExecuteNonQueryAsync(ct);
            await AddScopedForeignKeyAsync(db, server, model, constraint, table, $"`{id}`", "`id`", ct);
        }
    }

    private static async Task AddManagementColumnsAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        (string Table, string Column, string Definition)[] columns =
        [
            ("empresa", "version", "INT NOT NULL DEFAULT 1"),
            ("unidade", "active", "TINYINT(1) NOT NULL DEFAULT 1"),
            ("unidade", "version", "INT NOT NULL DEFAULT 1"),
            ("convite", "revoked", "DATETIME(6) NULL"),
            ("cliente", "version", "INT NOT NULL DEFAULT 1"),
            ("cliente_unidade", "active", "TINYINT(1) NOT NULL DEFAULT 1"),
            ("cliente_unidade", "version", "INT NOT NULL DEFAULT 1"),
            ("ordem", "archived", "TINYINT(1) NOT NULL DEFAULT 0"),
            ("estoque", "active", "TINYINT(1) NOT NULL DEFAULT 1"),
            ("estoque", "name", "VARCHAR(150) NOT NULL DEFAULT ''")
        ];
        foreach (var (suffix, column, definition) in columns)
            await AddColumnAsync(db, connection, suffix, column, definition, ct);
    }

    private static async Task AddSecurityEquipmentLinksAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        var asset = db.Table("equipamento_instalado");
        foreach (var suffix in new[] { "ocorrencia", "visita_agendada", "plano_preventivo" })
        {
            await AddColumnAsync(db, connection, suffix, "asset_id", "CHAR(36) NULL", ct);
            var table = db.Table(suffix);
            await EnsureConstraintAsync(connection, table, db.Table(suffix + "_equipamento_fk"), $"""
                FOREIGN KEY (company_id, branch_id, site_id, system_id, asset_id)
                REFERENCES `{asset}` (company_id, branch_id, site_id, system_id, id) ON DELETE RESTRICT
                """, ct);
            if (suffix != "plano_preventivo")
                await EnsureConstraintAsync(connection, table, db.Table(suffix + "_equipamento_ck"),
                    "CHECK (asset_id IS NULL OR system_id IS NOT NULL)", ct);
        }
    }

    private static async Task EnsureConstraintAsync(MySqlConnection connection, string table, string name, string definition, CancellationToken ct)
    {
        await using var check = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND CONSTRAINT_NAME = @name
            """, connection);
        check.Parameters.AddWithValue("@table", table);
        check.Parameters.AddWithValue("@name", name);
        if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) == 0)
            await ExecuteAsync(connection, $"ALTER TABLE `{table}` ADD CONSTRAINT `{name}` {definition}", ct);
    }

    private static async Task UpgradeWaterOrderAgendaAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        await AddColumnAsync(db, connection, "ordem", "water_scheduled_at", "DATETIME(6) NULL", ct);
        await AddColumnAsync(db, connection, "documento_envio", "order_id", "CHAR(36) NULL", ct);
        var deliveries = db.Table("documento_envio");
        var orders = db.Table("ordem");
        var foreignKey = db.Table("documento_envio_ordem_fk");
        await EnsureConstraintAsync(connection, deliveries, foreignKey,
            $"FOREIGN KEY (`company_id`, `branch_id`, `order_id`) REFERENCES `{orders}` (`company_id`, `branch_id`, `id`) ON DELETE RESTRICT", ct);

        var previous = db.Table("documento_envio_origem");
        var current = db.Table("documento_envio_origem_v2");
        await using var check = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND CONSTRAINT_NAME = @name
            """, connection);
        check.Parameters.AddWithValue("@table", deliveries);
        check.Parameters.AddWithValue("@name", previous);
        if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) > 0)
            await ExecuteAsync(connection, $"ALTER TABLE `{deliveries}` DROP CHECK `{previous}`, ADD CONSTRAINT `{current}` CHECK ((loan_id IS NOT NULL) + (contract_id IS NOT NULL) + (order_id IS NOT NULL) = 1)", ct);
    }

    private static async Task AddColumnAsync(TonniDb db, MySqlConnection connection, string suffix, string column, string definition, CancellationToken ct)
    {
        var table = db.Table(suffix);
        await using var check = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = @table AND column_name = @column
            """, connection);
        check.Parameters.AddWithValue("@table", table);
        check.Parameters.AddWithValue("@column", column);
        if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) == 0)
            await ExecuteAsync(connection, $"ALTER TABLE `{table}` ADD COLUMN `{column}` {definition}", ct);
    }

    private static async Task UpgradeClimatePortalWarrantyAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        const string source = "portal_clima_link";
        await AddColumnAsync(db, connection, source, "warranty_id", "CHAR(36) NULL", ct);
        await AddScopedForeignKeyAsync(db, connection, source, "portal_garantia_fk", "garantia_clima", "`warranty_id`", "`id`", ct);
        var table = db.Table(source);
        var previous = db.Table("portal_origem");
        var current = db.Table("portal_origem_v31");
        await using var constraints = new MySqlCommand("""
            SELECT CONSTRAINT_NAME FROM information_schema.TABLE_CONSTRAINTS
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND CONSTRAINT_NAME IN (@previous, @current)
            """, connection);
        constraints.Parameters.AddWithValue("@table", table);
        constraints.Parameters.AddWithValue("@previous", previous);
        constraints.Parameters.AddWithValue("@current", current);
        var found = new HashSet<string>();
        await using (var rows = await constraints.ExecuteReaderAsync(ct))
            while (await rows.ReadAsync(ct)) found.Add(rows.GetString(0));
        if (!found.Contains(current))
            await ExecuteAsync(connection, $"""
                ALTER TABLE `{table}` ADD CONSTRAINT `{current}`
                    CHECK ((stage_document_id IS NOT NULL) + (quote_id IS NOT NULL) + (warranty_id IS NOT NULL) = 1)
                """, ct);
        if (found.Contains(previous))
            await ExecuteAsync(connection, $"ALTER TABLE `{table}` DROP CHECK `{previous}`", ct);
    }

    private static async Task UpgradeClimatePortalPmocAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        const string source = "portal_clima_link";
        await AddColumnAsync(db, connection, source, "site_pmoc_edition_id", "CHAR(36) NULL", ct);
        await AddScopedForeignKeyAsync(db, connection, source, "portal_pmoc_local_fk", "pmoc_local_clima_emissao", "`site_pmoc_edition_id`", "`id`", ct);
        var table = db.Table(source);
        var oldCheck = db.Table("portal_origem_v31");
        var currentCheck = db.Table("portal_origem_v46");
        await EnsureConstraintAsync(connection, table, currentCheck,
            "CHECK ((stage_document_id IS NOT NULL) + (quote_id IS NOT NULL) + (warranty_id IS NOT NULL) + (site_pmoc_edition_id IS NOT NULL) = 1)", ct);
        await using var check = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND CONSTRAINT_NAME = @name
            """, connection);
        check.Parameters.AddWithValue("@table", table);
        check.Parameters.AddWithValue("@name", oldCheck);
        if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) != 0)
            await ExecuteAsync(connection, $"ALTER TABLE `{table}` DROP CHECK `{oldCheck}`", ct);
    }

    private static async Task UpgradeClimateCommissionsAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        const string cost = "custo_clima";
        const string bill = "lancamento_clima";
        await CreateTablesAsync(db, connection, ["regra_comissao_clima"], ct);
        (string Column, string Definition)[] columns =
        [
            ("commission_rule_id", "CHAR(36) NULL"), ("commission_mode", "VARCHAR(30) NULL"),
            ("commission_rate", "DECIMAL(14,2) NULL"), ("commission_basis", "DECIMAL(14,2) NULL"),
            ("commission_rule_version", "INT NULL"), ("commission_source_bill_id", "CHAR(36) NULL")
        ];
        foreach (var (column, definition) in columns)
            await AddColumnAsync(db, connection, cost, column, definition, ct);
        await AddUniqueKeyAsync(db, connection, cost, "custo_clima_escopo", "`company_id`, `branch_id`, `id`", ct);
        await AddUniqueKeyAsync(db, connection, cost, "custo_comissao_ordem", "`company_id`, `branch_id`, `order_id`, `commission_rule_id`", ct);
        await AddScopedForeignKeyAsync(db, connection, cost, "custo_comissao_fk", "regra_comissao_clima", "`commission_rule_id`", "`id`", ct);
        await AddColumnAsync(db, connection, bill, "commission_cost_id", "CHAR(36) NULL", ct);
        await AddUniqueKeyAsync(db, connection, bill, "lancamento_comissao_unico", "`company_id`, `branch_id`, `commission_cost_id`", ct);
        await AddScopedForeignKeyAsync(db, connection, bill, "lancamento_comissao_fk", cost, "`commission_cost_id`", "`id`", ct);
    }

    private static async Task BackfillRentalBookingsAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        var bookings = db.Table("reserva_carteira");
        var reservations = db.Table("reserva");
        var orders = db.Table("ordem");
        var quotes = db.Table("orcamento_locacao");
        var events = db.Table("ordem_evento");
        var items = db.Table("reserva_carteira_item");
        var assets = db.Table("cadastro_item");
        await ExecuteAsync(connection, $"""
            INSERT INTO `{bookings}` (id, company_id, branch_id, client_unit_id, owner_id, order_id, quote_id,
                starts, ends, created, confirmed, version, create_hash)
            SELECT o.id, o.company_id, o.branch_id, o.client_unit_id, o.assigned_id, o.id, q.id,
                periods.starts, periods.ends, COALESCE(e.created, o.created), COALESCE(e.created, o.created), 1, ''
            FROM (SELECT company_id, branch_id, order_id, MIN(starts) AS starts, MAX(ends) AS ends
                FROM `{reservations}` GROUP BY company_id, branch_id, order_id) periods
            JOIN `{orders}` o ON o.company_id=periods.company_id AND o.branch_id=periods.branch_id AND o.id=periods.order_id
            LEFT JOIN `{quotes}` q ON q.company_id=o.company_id AND q.branch_id=o.branch_id AND q.order_id=o.id
            LEFT JOIN (SELECT company_id, branch_id, order_id, MIN(created) AS created FROM `{events}`
                WHERE stage='reservas' AND held=0 GROUP BY company_id, branch_id, order_id) e
                ON e.company_id=o.company_id AND e.branch_id=o.branch_id AND e.order_id=o.id
            WHERE NOT EXISTS (SELECT 1 FROM `{bookings}` b WHERE b.company_id=o.company_id AND b.branch_id=o.branch_id AND b.order_id=o.id)
            """, ct);
        await ExecuteAsync(connection, $"""
            INSERT INTO `{items}` (id, company_id, branch_id, booking_id, asset_id, code, name)
            SELECT r.id, b.company_id, b.branch_id, b.id, a.id, r.asset, COALESCE(a.name, '')
            FROM (SELECT company_id, branch_id, order_id, asset, MIN(id) AS id FROM `{reservations}`
                GROUP BY company_id, branch_id, order_id, asset) r
            JOIN `{bookings}` b ON b.company_id=r.company_id AND b.branch_id=r.branch_id AND b.order_id=r.order_id
            LEFT JOIN `{assets}` a ON a.company_id=r.company_id AND a.branch_id=r.branch_id AND a.code=r.asset
            WHERE NOT EXISTS (SELECT 1 FROM `{items}` i WHERE i.company_id=b.company_id AND i.branch_id=b.branch_id
                AND i.booking_id=b.id AND i.code=r.asset)
            """, ct);
    }

    private static async Task UpgradeSstPpeTermAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        const string suffix = "epi_assinatura";
        var table = db.Table(suffix);
        var previous = db.Table("epi_assinatura_origem_ck");
        var current = db.Table("epi_assinatura_origem_v71_ck");
        await AddColumnAsync(db, connection, suffix, "term_number", "SMALLINT UNSIGNED NULL", ct);
        await AddUniqueKeyAsync(db, connection, suffix, "epi_termo_numero_uk", "`company_id`, `branch_id`, `term_number`", ct);
        await AddIndexAsync(db, connection, suffix, "epi_termo_trabalhador_idx", "`company_id`, `branch_id`, `worker_id`, `term_number`", ct, unique: false);
        await using var command = new MySqlCommand("""
            SELECT CONSTRAINT_NAME FROM information_schema.TABLE_CONSTRAINTS
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @table AND CONSTRAINT_NAME IN (@previous, @current)
            """, connection);
        command.Parameters.AddWithValue("@table", table);
        command.Parameters.AddWithValue("@previous", previous);
        command.Parameters.AddWithValue("@current", current);
        var found = new HashSet<string>();
        await using (var rows = await command.ExecuteReaderAsync(ct))
            while (await rows.ReadAsync(ct)) found.Add(rows.GetString(0));
        if (!found.Contains(current))
            await ExecuteAsync(connection, $"""
                ALTER TABLE `{table}` ADD CONSTRAINT `{current}`
                    CHECK ((delivery_id IS NOT NULL) + (kit_issue_id IS NOT NULL) + (term_number IS NOT NULL) = 1)
                """, ct);
        if (found.Contains(previous))
            await ExecuteAsync(connection, $"ALTER TABLE `{table}` DROP CHECK `{previous}`", ct);
    }

    private static async Task CreateTablesAsync(TonniDb db, MySqlConnection connection, IReadOnlyList<string> suffixes, CancellationToken ct)
    {
        var model = db.GetService<IDesignTimeModel>().Model;
        var tables = suffixes.Select(db.Table).ToHashSet(StringComparer.Ordinal);
        var operations = db.GetService<IMigrationsModelDiffer>().GetDifferences(null, model.GetRelationalModel());
        var generator = db.GetService<IMigrationsSqlGenerator>();
        foreach (var operation in operations)
        {
            var table = operation switch
            {
                CreateTableOperation create => create.Name,
                CreateIndexOperation index => index.Table,
                _ => ""
            };
            if (!tables.Contains(table)) continue;
            if (await SchemaOperationExistsAsync(connection, operation, ct)) continue;
            foreach (var command in generator.Generate([operation], model))
                await ExecuteAsync(connection, command.CommandText, ct);
        }
    }

    private static async Task<bool> SchemaOperationExistsAsync(MySqlConnection connection, MigrationOperation operation, CancellationToken ct)
    {
        const string tables = "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name=@table";
        var (sql, table, name) = operation switch
        {
            CreateTableOperation create => (tables, create.Name, (string?)null),
            CreateIndexOperation index => ("SELECT COUNT(*) FROM information_schema.statistics WHERE table_schema=DATABASE() AND table_name=@table AND index_name=@name", index.Table, index.Name),
            AddForeignKeyOperation key => ("SELECT COUNT(*) FROM information_schema.referential_constraints WHERE constraint_schema=DATABASE() AND table_name=@table AND constraint_name=@name", key.Table, key.Name),
            _ => ("", "", null)
        };
        if (sql.Length == 0) return false;
        await using var check = new MySqlCommand(sql, connection);
        check.Parameters.AddWithValue("@table", table);
        if (name is not null) check.Parameters.AddWithValue("@name", name);
        return Convert.ToInt32(await check.ExecuteScalarAsync(ct)) != 0;
    }

    private static async Task AddDocumentLinkAsync(TonniDb db, MySqlConnection connection, CancellationToken ct)
    {
        var table = db.Table("config_fluxo");
        var key = db.Table("config_fluxo_modelo_fk");
        await using var column = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.columns
            WHERE table_schema = DATABASE() AND table_name = @table AND column_name = 'document_revision_id'
            """, connection);
        column.Parameters.AddWithValue("@table", table);
        if (Convert.ToInt32(await column.ExecuteScalarAsync(ct)) == 0)
            await ExecuteAsync(connection, $"ALTER TABLE `{table}` ADD COLUMN `document_revision_id` CHAR(36) NULL", ct);
        await using var constraint = new MySqlCommand("""
            SELECT COUNT(*) FROM information_schema.referential_constraints
            WHERE constraint_schema = DATABASE() AND table_name = @table AND constraint_name = @key
            """, connection);
        constraint.Parameters.AddWithValue("@table", table);
        constraint.Parameters.AddWithValue("@key", key);
        if (Convert.ToInt32(await constraint.ExecuteScalarAsync(ct)) == 0)
            await ExecuteAsync(connection, $"""
                ALTER TABLE `{table}` ADD CONSTRAINT `{key}` FOREIGN KEY (`company_id`, `document_revision_id`)
                REFERENCES `{db.Table("modelo_revisao")}` (`company_id`, `id`) ON DELETE RESTRICT
                """, ct);
    }

    public static async Task ProvisionCompanyAsync(TonniDb db, CancellationToken ct)
    {
        string Need(string key) => Environment.GetEnvironmentVariable(key) ?? throw new InvalidOperationException("Configure " + key);
        var product = Products.Find(Need("TONNI_PRODUCT")) ?? throw new InvalidOperationException("Segmento inválido.");
        var email = Need("TONNI_PROVISION_ADMIN_EMAIL").Trim().ToLowerInvariant();
        if (!System.Net.Mail.MailAddress.TryCreate(email, out _)) throw new InvalidOperationException("E-mail inválido.");
        var company = new Company { Name = Need("TONNI_PROVISION_COMPANY"), TaxId = Need("TONNI_PROVISION_CNPJ") };
        var branch = new Branch { CompanyId = company.Id, Name = "Matriz", City = Need("TONNI_PROVISION_CITY"), Headquarters = true };
        var token = Token();
        var invitation = new Invitation { CompanyId = company.Id, BranchId = branch.Id, Email = email, Role = Roles.Administrator,
            Permissions = Permission.Standard, TokenHash = Hash(token), Expires = DateTimeOffset.UtcNow.AddDays(2) };
        var origin = new Uri(Need("TONNI_PUBLIC_ORIGIN"), UriKind.Absolute);
        if (origin.Scheme != "https") throw new InvalidOperationException("Use uma origem HTTPS.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.AddRange(company, branch, invitation);
        if (product.Slug == "climatizacao") db.ClimateReferences.AddRange(ClimateReference.TypesFor(branch));
        var protection = DataProtectionProvider.Create(new DirectoryInfo(Path.GetFullPath(Need("TONNI_KEY_DIRECTORY"))),
            builder => builder.UseTonniIdentityKeys(product, Need("TONNI_KEY_DIRECTORY")));
        IdentityOutbox.Add(db, protection, new IdentityMessage(email, "Convite Tonni · " + product.Name,
            "Aceite o convite em " + origin.GetLeftPart(UriPartial.Authority) + product.Prefix + "/ativar?codigo=" + token), invitation.Expires, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    internal static async Task SeedAsync(TonniDb db, Product product, IObjectStore? store, string fixtures, CancellationToken ct)
    {
        if (await db.Companies.IgnoreQueryFilters().AnyAsync(ct)) return;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var issuer = "tonni-local:" + product.Slug;
        Account User(string username, string name)
        {
            var subject = Hash("tonni-demo/" + product.Slug + "/" + username)[..32].ToLowerInvariant();
            return new Account { Issuer = issuer, Subject = Guid.ParseExact(subject, "N").ToString(), Name = name, Email = username + "@tonni.test" };
        }
        var admin = User("admin", "Patrícia Melo");
        var technician = User("tecnico", "Marina Souza");
        var support = User("suporte", "Equipe Tonni");
        var clinician = User("clinico", "Helena Prado");
        db.AddRange(admin, technician, support);
        if (product.Slug == "sst") db.Add(clinician);
        var now = DateTimeOffset.UtcNow;
        var image = Path.Combine(fixtures, product.Slug + ".png");
        for (var index = 0; index < product.Companies.Length; index++)
        {
            var company = new Company { Name = product.Companies[index] };
            db.Companies.Add(company);
            var client = new Client { CompanyId = company.Id, Name = index == 0 ? "Edifício Alameda · Demonstração" : "Centro Empresarial Ipê · Demonstração" };
            db.Clients.Add(client);
            for (var branchIndex = 0; branchIndex < 3; branchIndex++)
            {
                var branch = new Branch { CompanyId = company.Id, City = branchIndex switch {0 => "Belo Horizonte", 1 => "Contagem", _ => "Nova Lima"},
                    Name = branchIndex switch {0 => "Matriz Belo Horizonte", 1 => "Filial Contagem", _ => "Filial Nova Lima"}, Headquarters = branchIndex == 0 };
                db.Branches.Add(branch);
                if (product.Slug == "climatizacao") db.ClimateReferences.AddRange(ClimateReference.TypesFor(branch));
                db.Memberships.Add(new Membership { CompanyId = company.Id, BranchId = branch.Id, AccountId = admin.Id,
                    Role = Roles.Administrator, Permissions = Permission.Standard });
                var technicianHere = index == 0 && branchIndex == 1;
                if (technicianHere)
                {
                    db.Memberships.Add(new Membership { CompanyId = company.Id, BranchId = branch.Id, AccountId = technician.Id,
                        Permissions = [Permission.Clients, Permission.Operations, Permission.Reports, Permission.Support] });
                    if (product.Slug == "sst")
                        db.Memberships.Add(new Membership { CompanyId = company.Id, BranchId = branch.Id, AccountId = clinician.Id,
                            Permissions = [Permission.Operations, Permission.Clinical] });
                }
                var local = new ClientUnit { CompanyId = company.Id, BranchId = branch.Id, ClientId = client.Id,
                    PestRegisteredAt = product.Slug == "dedetizacao" ? now : null,
                    RentalRegisteredAt = product.Slug == "locacao" ? now : null,
                    Address = $"Unidade de demonstração {branchIndex + 1}", Contact = "Contato de demonstração", Email = "cliente@tonni.test" };
                db.ClientUnits.Add(local);
                db.ClientContacts.Add(new ClientContact { CompanyId = company.Id, BranchId = branch.Id, ClientUnitId = local.Id,
                    Name = "Responsável da unidade " + (branchIndex + 1), JobTitle = "Atendimento", Email = "contato@tonni.test", PreferredChannel = "E-mail" });
                db.ClientAddresses.Add(new ClientAddress { CompanyId = company.Id, BranchId = branch.Id, ClientUnitId = local.Id,
                    Name = "Recepção", Street = "Rua de Demonstração", Number = (100 + branchIndex).ToString(), District = "Centro", City = branch.City, State = "MG" });
                db.Orders.Add(new WorkOrder { CompanyId = company.Id, BranchId = branch.Id, ClientUnitId = local.Id,
                    AssignedId = technicianHere ? technician.Id : admin.Id, Title = product.CaseName + " · exemplo " + (branchIndex + 1),
                    Created = now.AddDays(-4), Due = now.AddDays(3) });
                foreach (var state in TicketStates.Demo)
                {
                    var author = technicianHere ? technician : admin;
                    var ticket = new Ticket { CompanyId = company.Id, BranchId = branch.Id, AuthorId = author.Id,
                        Subject = state == TicketStates.Active ? product.Title + " · dúvida na operação"
                            : state == TicketStates.Closed ? "Ajuste na seleção de filial" : "Orientação sobre exportação",
                        Category = state == TicketStates.Active ? "Funcionamento do sistema" : "Dúvida de uso",
                        Priority = state == TicketStates.Active ? "Alta" : "Normal",
                        Status = state, Created = now.AddDays(-2), Updated = now.AddDays(-1), Version = 2 };
                    var message = new TicketMessage { CompanyId = company.Id, BranchId = branch.Id, TicketId = ticket.Id, AuthorId = author.Id,
                        Author = author.Name, Sequence = 1, Text = state == TicketStates.Active
                            ? $"Precisamos conferir {product.Stages.FirstOrDefault()?.Title.ToLowerInvariant() ?? "a ficha"} antes de avançar com a operação."
                            : "Gostaríamos de confirmar o procedimento para esta filial.", Created = ticket.Created };
                    var reply = new TicketMessage { CompanyId = company.Id, BranchId = branch.Id, TicketId = ticket.Id, AuthorId = support.Id,
                        Author = support.Name, Sequence = 2, Text = state == TicketStates.Active
                            ? $"Recebemos a evidência. Vamos conferir os campos da etapa e as permissões da filial em {product.Name}."
                            : "Recebemos sua solicitação e conferimos o contexto da unidade.", Support = true, Created = ticket.Updated };
                    db.AddRange(ticket, message, reply, new TicketHistory { CompanyId = company.Id, BranchId = branch.Id,
                        TicketId = ticket.Id, ActorId = support.Id, Status = state, Created = ticket.Updated });
                    if (store is not null && state == TicketStates.Active && File.Exists(image))
                    {
                        var bytes = await File.ReadAllBytesAsync(image, ct);
                        var key = $"{company.Id:N}/{branch.Id:N}/{Guid.NewGuid():N}";
                        await store.PutAsync(key, bytes, "image/png", ct);
                        db.Files.Add(new TicketFile { CompanyId = company.Id, BranchId = branch.Id, MessageId = message.Id,
                            Name = "captura-" + product.Slug + ".png", MediaType = "image/png", Length = bytes.Length, ObjectKey = key });
                    }
                }
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private static string Token() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Literal(string value) => "'" + value.Replace("'", "''") + "'";
    private static async Task ExecuteAsync(MySqlConnection db, string sql, CancellationToken ct)
    {
        await using var cmd = new MySqlCommand(sql, db);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
