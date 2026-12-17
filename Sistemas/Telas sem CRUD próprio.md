# Telas sem CRUD próprio no protótipo Tonni

Das 66 telas de domínio, 23 têm consulta, ações de operação ou cadastro parcial. As listas por segmento também mostram 499 prévias sem CRUD próprio. Em 32 delas, o atalho de gestão abre a rotina correspondente do Tonni.

| Segmento | Telas operacionais sem CRUD completo | Prévias sem CRUD próprio | Prévias com atalho de gestão |
|---|---:|---:|---:|
| Logística | 6 | 192 | 2 |
| Advocacia | 1 | 85 | 17 |
| Contabilidade | 4 | 123 | 5 |
| Recarga de veículos elétricos | 6 | 40 | 5 |
| Busca de editais | 4 | 28 | 0 |
| Videoconferência corporativa | 2 | 31 | 3 |
| **Total** | **23** | **499** | **32** |

O painel, o Mapa de telas, o fluxo guiado, as entradas e os painéis da sala de reunião são navegação, acesso ou controles de sessão. A matriz de cobertura contém a contagem das rotas e dos cenários testados. [Matriz de cobertura](<Matriz de cobertura dos seis segmentos.md>).

## Logística

### Telas operacionais

| Tela | Função disponível |
|---|---|---|
| [Estoque por lote](../protótipo/logistica/index.html#/estoque) | Alocar localização |
| [Romaneios e entregas](../protótipo/logistica/index.html#/entregas) | Gerar romaneio a partir de um pedido e simular entrega |
| [Movimentações](../protótipo/logistica/index.html#/movimentacoes) | Consultar o histórico de estoque |
| [Extrato do depositante](../protótipo/logistica/index.html#/relatorio) | Consultar o extrato do depositante |
| [Devoluções](../protótipo/logistica/index.html#/devolucoes) | Registrar e consultar devoluções |
| [Transferências e localização](../protótipo/logistica/index.html#/transferencias) | Registrar e consultar transferências |

### Edição e exclusão condicionadas pela situação

| Cadastro | Situação elegível |
|---|---|
| [Recebimento](../protótipo/logistica/index.html#/recebimento) | Aguardando alocação ou Alocado, com saldo integral e sem vínculos ou movimentações posteriores |
| [Pedidos e separação](../protótipo/logistica/index.html#/pedidos) | A separar |
| [Frota e manutenção](../protótipo/logistica/index.html#/frota) | Disponível |
| [Docas e agendamentos](../protótipo/logistica/index.html#/docas) | Agendada |
| [Inventário e contagem](../protótipo/logistica/index.html#/inventarios) | Pendente |
| [Manutenções da frota](../protótipo/logistica/index.html#/manutencoes) | Em manutenção |
| [Documentos de transporte](../protótipo/logistica/index.html#/transporte) | Rascunho |

### Prévias sem CRUD próprio

| Origem | Tela | Gestão de registros |
|---|---|---|
| DotCompany Transportadora | [P-01 · Acesso à demonstração](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/P-01) | Prévia do inventário |
| DotCompany Transportadora | [P-02 · Aviso de entrada](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/P-02) | Prévia do inventário |
| DotCompany Transportadora | [S-02 · Motoristas](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-02) | Prévia do inventário |
| DotCompany Transportadora | [S-03 · Avaliação Colaboradores](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-03) | Prévia do inventário |
| DotCompany Transportadora | [S-04 · Dashboard](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-04) | Prévia do inventário |
| DotCompany Transportadora | [S-05 · CT-e emitidos](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-05) | Prévia do inventário |
| DotCompany Transportadora | [S-07 · Inutilizar Numeracao](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-07) | Prévia do inventário |
| DotCompany Transportadora | [S-08 · Configurações CT-e](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-08) | Prévia do inventário |
| DotCompany Transportadora | [S-09 · Lista de O.S.](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-09) | Prévia do inventário |
| DotCompany Transportadora | [S-11 · Catálogo de serviços](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-11) | Prévia do inventário |
| DotCompany Transportadora | [S-12 · Parâmetros da oficina](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-12) | Prévia do inventário |
| DotCompany Transportadora | [S-13 · Dashboard](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-13) | Prévia do inventário |
| DotCompany Transportadora | [S-15 · Todos os MDF-e](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-15) | Prévia do inventário |
| DotCompany Transportadora | [S-16 · Parâmetros](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-16) | Prévia do inventário |
| DotCompany Transportadora | [S-17 · Dashboard](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-17) | Prévia do inventário |
| DotCompany Transportadora | [S-18 · OS de Transporte](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-18) | Prévia do inventário |
| DotCompany Transportadora | [S-19 · Rotas de entrega](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-19) | Prévia do inventário |
| DotCompany Transportadora | [S-20 · Modelos de Rota](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-20) | Prévia do inventário |
| DotCompany Transportadora | [S-21 · App do Motorista](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-21) | Prévia do inventário |
| DotCompany Transportadora | [S-22 · Rastreio ao vivo](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-22) | Prévia do inventário |
| DotCompany Transportadora | [S-23 · Romaneio](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-23) | Prévia do inventário |
| DotCompany Transportadora | [S-24 · Painel da armazenagem](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-24) | Prévia do inventário |
| DotCompany Transportadora | [S-25 · Escanear etiqueta](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-25) | Prévia do inventário |
| DotCompany Transportadora | [S-26 · Unidades de armazenagem](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-26) | Prévia do inventário |
| DotCompany Transportadora | [S-28 · Endereços do galpão](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-28) | Prévia do inventário |
| DotCompany Transportadora | [S-29 · Rastreio por NF](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-29) | Prévia do inventário |
| DotCompany Transportadora | [S-30 · Mapa de ocupação](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-30) | Prévia do inventário |
| DotCompany Transportadora | [S-31 · Inventário](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-31) | Prévia do inventário |
| DotCompany Transportadora | [S-32 · Relatórios](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-32) | Prévia do inventário |
| DotCompany Transportadora | [S-33 · Indicadores](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-33) | Prévia do inventário |
| DotCompany Transportadora | [S-34 · Conciliação](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-34) | Prévia do inventário |
| DotCompany Transportadora | [S-35 · Configurar armazenagem](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-35) | Prévia do inventário |
| DotCompany Transportadora | [S-36 · MDF-e (Manifesto de Carga)](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-36) | Prévia do inventário |
| DotCompany Transportadora | [S-37 · Cotação de Frete](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-37) | Prévia do inventário |
| DotCompany Transportadora | [S-38 · Cotações Salvas](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-38) | Prévia do inventário |
| DotCompany Transportadora | [S-39 · Tabela de Frete](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-39) | Prévia do inventário |
| DotCompany Transportadora | [S-40 · Veículos da Frota](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-40) | Prévia do inventário |
| DotCompany Transportadora | [S-41 · Combustível](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-41) | Prévia do inventário |
| DotCompany Transportadora | [S-42 · Multas & Sinistros](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-42) | Prévia do inventário |
| DotCompany Transportadora | [S-43 · Manutenção & Preventiva](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-43) | Prévia do inventário |
| DotCompany Transportadora | [S-44 · Documentos & Seguros](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-44) | Prévia do inventário |
| DotCompany Transportadora | [S-45 · Colaboradores](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-45) | Prévia do inventário |
| DotCompany Transportadora | [S-46 · Vales / Adiantamentos](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-46) | Prévia do inventário |
| DotCompany Transportadora | [S-47 · Acerto de vales](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-47) | Prévia do inventário |
| DotCompany Transportadora | [S-48 · Comissões](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-48) | Prévia do inventário |
| DotCompany Transportadora | [S-49 · Pagamentos a transportadores parceiros](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-49) | Prévia do inventário |
| DotCompany Transportadora | [S-50 · Rentabilidade e alertas de consumo](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-50) | Prévia do inventário |
| DotCompany Transportadora | [S-51 · Relatórios da frota](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-51) | Prévia do inventário |
| DotCompany Transportadora | [S-52 · Indicadores da operação](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-52) | Prévia do inventário |
| DotCompany Transportadora | [S-53 · Cobrança da Transportadora](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-53) | Prévia do inventário |
| DotCompany Transportadora | [S-54 · Ligar/Desligar Recursos](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-54) | Prévia do inventário |
| DotCompany Transportadora | [S-55 · Rastreador GPS](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-55) | Prévia do inventário |
| DotCompany Transportadora | [S-56 · Fatura mensal por cliente](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-56) | Prévia do inventário |
| DotCompany Transportadora | [S-57 · Dashboard](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-57) | Prévia do inventário |
| DotCompany Transportadora | [S-59 · Fechamento de comissões (mês)](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-59) | Prévia do inventário |
| DotCompany Transportadora | [S-60 · Regras de Cálculo](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-60) | Prévia do inventário |
| DotCompany Transportadora | [S-61 · Tipos de Comissão](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-61) | Prévia do inventário |
| DotCompany Transportadora | [S-62 · Relatório por pessoa (período)](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-62) | Prévia do inventário |
| DotCompany Transportadora | [S-63 · Por Período](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-63) | Prévia do inventário |
| DotCompany Transportadora | [S-64 · Consolidado](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-64) | Prévia do inventário |
| DotCompany Transportadora | [S-65 · Comissões por pessoa (mês)](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-65) | Prévia do inventário |
| DotCompany Transportadora | [S-66 · Dashboard](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-66) | Prévia do inventário |
| DotCompany Transportadora | [S-67 · Central de Vencimentos](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-67) | Prévia do inventário |
| DotCompany Transportadora | [S-70 · Viagens](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-70) | Prévia do inventário |
| DotCompany Transportadora | [S-72 · Reservas de veículos](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-72) | Prévia do inventário |
| DotCompany Transportadora | [S-75 · Registrar saída ou retorno](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-75) | Prévia do inventário |
| DotCompany Transportadora | [S-76 · Checklists Realizados](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-76) | Prévia do inventário |
| DotCompany Transportadora | [S-78 · Tipos de Checklist](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-78) | Prévia do inventário |
| DotCompany Transportadora | [S-81 · Postos de combustível](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-81) | Prévia do inventário |
| DotCompany Transportadora | [S-84 · Pneus](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-84) | Prévia do inventário |
| DotCompany Transportadora | [S-88 · Seguros](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-88) | Prévia do inventário |
| DotCompany Transportadora | [S-90 · Acidentes e sinistros](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-90) | Prévia do inventário |
| DotCompany Transportadora | [S-91 · Registrar acidente ou sinistro](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-91) | Prévia do inventário |
| DotCompany Transportadora | [S-92 · Histórico de alertas](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-92) | Prévia do inventário |
| DotCompany Transportadora | [S-93 · Consumo de combustível](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-93) | Prévia do inventário |
| DotCompany Transportadora | [S-94 · Relatório de manutenções](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-94) | Prévia do inventário |
| DotCompany Transportadora | [S-95 · Relatório de custos](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-95) | Prévia do inventário |
| DotCompany Transportadora | [S-96 · Montar romaneio](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-96) | Prévia do inventário |
| DotCompany Transportadora | [S-99 · Detalhe de cte](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-99) | Prévia do inventário |
| DotCompany Transportadora | [S-100 · MDF-E EM ABERTO 0 1 encerrados · sem pendencia](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-100) | Prévia do inventário |
| DotCompany Transportadora | [S-101 · Detalhe de veiculo](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-101) | Prévia do inventário |
| DotCompany Transportadora | [S-102 · Detalhe de motorista](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-102) | Prévia do inventário |
| DotCompany Transportadora | [S-103 · Detalhe de cte](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-103) | Prévia do inventário |
| DotCompany Transportadora | [S-105 · Ocupação por depósito](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-105) | Prévia do inventário |
| DotCompany Transportadora | [S-113 · Cockpit da transportadora](../protótipo/logistica/index.html#/inventario/dotcompany-transportadora/S-113) | Prévia do inventário |
| Drivvo Frota | [P-01 · Entrada para teste de frota](../protótipo/logistica/index.html#/inventario/drivvo/P-01) | Prévia do inventário |
| Drivvo Frota | [S-01 · Histórico](../protótipo/logistica/index.html#/inventario/drivvo/S-01) | Prévia do inventário |
| Drivvo Frota | [S-02 · Relatórios](../protótipo/logistica/index.html#/inventario/drivvo/S-02) | Prévia do inventário |
| Drivvo Frota | [S-03 · Veículos](../protótipo/logistica/index.html#/inventario/drivvo/S-03) | Prévia do inventário |
| Drivvo Frota | [S-04 · Mais](../protótipo/logistica/index.html#/inventario/drivvo/S-04) | Prévia do inventário |
| Drivvo Frota | [S-05 · Seletor de veículo](../protótipo/logistica/index.html#/inventario/drivvo/S-05) | Prévia do inventário |
| Drivvo Frota | [S-06 · Histórico · Caminhão](../protótipo/logistica/index.html#/inventario/drivvo/S-06) | Prévia do inventário |
| Drivvo Frota | [S-07 · Relatórios · Mais filtros](../protótipo/logistica/index.html#/inventario/drivvo/S-07) | Prévia do inventário |
| Drivvo Frota | [S-08 · Relatórios · Seleção de veículo](../protótipo/logistica/index.html#/inventario/drivvo/S-08) | Prévia do inventário |
| Drivvo Frota | [S-10 · Configurações · Unidade de capacidade](../protótipo/logistica/index.html#/inventario/drivvo/S-10) | Prévia do inventário |
| Drivvo Frota | [S-11 · Relatórios · Abastecimento](../protótipo/logistica/index.html#/inventario/drivvo/S-11) | Prévia do inventário |
| Drivvo Frota | [S-12 · Relatórios · Despesa](../protótipo/logistica/index.html#/inventario/drivvo/S-12) | Prévia do inventário |
| Drivvo Frota | [S-13 · Relatórios · Receita](../protótipo/logistica/index.html#/inventario/drivvo/S-13) | Prévia do inventário |
| Drivvo Frota | [S-14 · Relatórios · Serviço](../protótipo/logistica/index.html#/inventario/drivvo/S-14) | Prévia do inventário |
| Drivvo Frota | [S-15 · Relatórios · Percurso](../protótipo/logistica/index.html#/inventario/drivvo/S-15) | Prévia do inventário |
| Drivvo Frota | [S-16 · Relatórios · Leitura](../protótipo/logistica/index.html#/inventario/drivvo/S-16) | Prévia do inventário |
| Drivvo Frota | [S-17 · Relatórios · Checklist](../protótipo/logistica/index.html#/inventario/drivvo/S-17) | Prévia do inventário |
| Drivvo Frota | [S-18 · Relatórios · Lembrete](../protótipo/logistica/index.html#/inventario/drivvo/S-18) | Prévia do inventário |
| Drivvo Frota | [S-19 · Mais · Minha conta](../protótipo/logistica/index.html#/inventario/drivvo/S-19) | Prévia do inventário |
| Drivvo Frota | [S-20 · Mais · Dados Fiscais](../protótipo/logistica/index.html#/inventario/drivvo/S-20) | Prévia do inventário |
| Drivvo Frota | [S-21 · Mais · Arquivos e armazenamento](../protótipo/logistica/index.html#/inventario/drivvo/S-21) | Prévia do inventário |
| Drivvo Frota | [S-22 · Mais · Combustíveis](../protótipo/logistica/index.html#/inventario/drivvo/S-22) | Prévia do inventário |
| Drivvo Frota | [S-23 · Mais · Postos de combustíveis](../protótipo/logistica/index.html#/inventario/drivvo/S-23) | Prévia do inventário |
| Drivvo Frota | [S-24 · Mais · Locais](../protótipo/logistica/index.html#/inventario/drivvo/S-24) | Prévia do inventário |
| Drivvo Frota | [S-25 · Mais · Tipos de serviço](../protótipo/logistica/index.html#/inventario/drivvo/S-25) | Prévia do inventário |
| Drivvo Frota | [S-26 · Mais · Tipos de despesa](../protótipo/logistica/index.html#/inventario/drivvo/S-26) | Prévia do inventário |
| Drivvo Frota | [S-27 · Mais · Tipos de receita](../protótipo/logistica/index.html#/inventario/drivvo/S-27) | Prévia do inventário |
| Drivvo Frota | [S-28 · Mais · Motivos](../protótipo/logistica/index.html#/inventario/drivvo/S-28) | Prévia do inventário |
| WMS Pro | [P-01 · Entrar na demonstração](../protótipo/logistica/index.html#/inventario/wms-pro/P-01) | Prévia do inventário |
| WMS Pro | [S-01 · Painel · Administrador](../protótipo/logistica/index.html#/inventario/wms-pro/S-01) | Prévia do inventário |
| WMS Pro | [S-02 · Recebimento](../protótipo/logistica/index.html#/inventario/wms-pro/S-02) | Prévia do inventário |
| WMS Pro | [S-03 · Docas](../protótipo/logistica/index.html#/inventario/wms-pro/S-03) | Prévia do inventário |
| WMS Pro | [S-04 · Estoque](../protótipo/logistica/index.html#/inventario/wms-pro/S-04) | Prévia do inventário |
| WMS Pro | [S-05 · Paletes](../protótipo/logistica/index.html#/inventario/wms-pro/S-05) | Prévia do inventário |
| WMS Pro | [S-06 · Pedidos](../protótipo/logistica/index.html#/inventario/wms-pro/S-06) | Prévia do inventário |
| WMS Pro | [S-07 · Expedição](../protótipo/logistica/index.html#/inventario/wms-pro/S-07) | Prévia do inventário |
| WMS Pro | [S-08 · Separação](../protótipo/logistica/index.html#/inventario/wms-pro/S-08) | Prévia do inventário |
| WMS Pro | [S-09 · Ondas](../protótipo/logistica/index.html#/inventario/wms-pro/S-09) | Prévia do inventário |
| WMS Pro | [S-10 · Embarques](../protótipo/logistica/index.html#/inventario/wms-pro/S-10) | Prévia do inventário |
| WMS Pro | [S-11 · Inventário](../protótipo/logistica/index.html#/inventario/wms-pro/S-11) | Prévia do inventário |
| WMS Pro | [S-12 · Produtos](../protótipo/logistica/index.html#/inventario/wms-pro/S-12) | Prévia do inventário |
| WMS Pro | [S-13 · Clientes](../protótipo/logistica/index.html#/inventario/wms-pro/S-13) | Prévia do inventário |
| WMS Pro | [S-14 · Fornecedores](../protótipo/logistica/index.html#/inventario/wms-pro/S-14) | Prévia do inventário |
| WMS Pro | [S-15 · Transportadoras](../protótipo/logistica/index.html#/inventario/wms-pro/S-15) | Prévia do inventário |
| WMS Pro | [S-16 · Armazéns](../protótipo/logistica/index.html#/inventario/wms-pro/S-16) | Prévia do inventário |
| WMS Pro | [S-17 · Importar planilhas](../protótipo/logistica/index.html#/inventario/wms-pro/S-17) | Prévia do inventário |
| WMS Pro | [S-18 · Faturamento](../protótipo/logistica/index.html#/inventario/wms-pro/S-18) | Atalho para [Faturamento de armazenagem](../protótipo/logistica/index.html#/faturamento) |
| WMS Pro | [S-19 · Relatórios](../protótipo/logistica/index.html#/inventario/wms-pro/S-19) | Prévia do inventário |
| WMS Pro | [S-20 · Auditoria](../protótipo/logistica/index.html#/inventario/wms-pro/S-20) | Prévia do inventário |
| WMS Pro | [S-21 · Ajuda](../protótipo/logistica/index.html#/inventario/wms-pro/S-21) | Prévia do inventário |
| WMS Pro | [S-22 · Equipe](../protótipo/logistica/index.html#/inventario/wms-pro/S-22) | Prévia do inventário |
| WMS Pro | [S-23 · Assinatura](../protótipo/logistica/index.html#/inventario/wms-pro/S-23) | Prévia do inventário |
| WMS Pro | [S-24 · Configurações](../protótipo/logistica/index.html#/inventario/wms-pro/S-24) | Prévia do inventário |
| WMS Pro | [S-25 · 1. O que é um WMS](../protótipo/logistica/index.html#/inventario/wms-pro/S-25) | Prévia do inventário |
| WMS Pro | [S-26 · 2. Anatomia do armazém](../protótipo/logistica/index.html#/inventario/wms-pro/S-26) | Prévia do inventário |
| WMS Pro | [S-27 · 3. Produto, lote, validade e palete](../protótipo/logistica/index.html#/inventario/wms-pro/S-27) | Prévia do inventário |
| WMS Pro | [S-28 · 4. Primeiros passos no WMS Pro](../protótipo/logistica/index.html#/inventario/wms-pro/S-28) | Prévia do inventário |
| WMS Pro | [S-29 · 5. Cadastros e importação](../protótipo/logistica/index.html#/inventario/wms-pro/S-29) | Prévia do inventário |
| WMS Pro | [S-30 · 6. Agenda de doca e aviso de recebimento](../protótipo/logistica/index.html#/inventario/wms-pro/S-30) | Prévia do inventário |
| WMS Pro | [S-31 · 7. Recebimento e conferência às cegas](../protótipo/logistica/index.html#/inventario/wms-pro/S-31) | Prévia do inventário |
| WMS Pro | [S-32 · 8. Armazenagem](../protótipo/logistica/index.html#/inventario/wms-pro/S-32) | Prévia do inventário |
| WMS Pro | [S-33 · 9. Devolução de cliente](../protótipo/logistica/index.html#/inventario/wms-pro/S-33) | Prévia do inventário |
| WMS Pro | [S-34 · 10. Saldos, lotes, FIFO e FEFO](../protótipo/logistica/index.html#/inventario/wms-pro/S-34) | Prévia do inventário |
| WMS Pro | [S-35 · 11. Paletes](../protótipo/logistica/index.html#/inventario/wms-pro/S-35) | Prévia do inventário |
| WMS Pro | [S-36 · 12. Quarentena e bloqueios](../protótipo/logistica/index.html#/inventario/wms-pro/S-36) | Prévia do inventário |
| WMS Pro | [S-37 · 13. Inventário](../protótipo/logistica/index.html#/inventario/wms-pro/S-37) | Prévia do inventário |
| WMS Pro | [S-38 · 14. Pedidos de expedição](../protótipo/logistica/index.html#/inventario/wms-pro/S-38) | Prévia do inventário |
| WMS Pro | [S-39 · 15. Saída e reserva de estoque](../protótipo/logistica/index.html#/inventario/wms-pro/S-39) | Prévia do inventário |
| WMS Pro | [S-40 · 16. Separação dirigida e ondas](../protótipo/logistica/index.html#/inventario/wms-pro/S-40) | Prévia do inventário |
| WMS Pro | [S-41 · 17. Conferência da separação](../protótipo/logistica/index.html#/inventario/wms-pro/S-41) | Prévia do inventário |
| WMS Pro | [S-42 · 18. Embarque](../protótipo/logistica/index.html#/inventario/wms-pro/S-42) | Prévia do inventário |
| WMS Pro | [S-43 · 19. NF-e de saída e cancelamentos](../protótipo/logistica/index.html#/inventario/wms-pro/S-43) | Prévia do inventário |
| WMS Pro | [S-44 · 20. Faturamento da armazenagem](../protótipo/logistica/index.html#/inventario/wms-pro/S-44) | Prévia do inventário |
| WMS Pro | [S-45 · 21. Dashboard e relatórios](../protótipo/logistica/index.html#/inventario/wms-pro/S-45) | Prévia do inventário |
| WMS Pro | [S-46 · 22. Auditoria, equipe e configurações](../protótipo/logistica/index.html#/inventario/wms-pro/S-46) | Prévia do inventário |
| WMS Pro | [S-47 · 23. Portal do cliente](../protótipo/logistica/index.html#/inventario/wms-pro/S-47) | Prévia do inventário |
| WMS Pro | [S-48 · 24. Glossário](../protótipo/logistica/index.html#/inventario/wms-pro/S-48) | Prévia do inventário |
| WMS Pro | [S-49 · 25. A jornada completa](../protótipo/logistica/index.html#/inventario/wms-pro/S-49) | Prévia do inventário |
| WMS Pro | [S-52 · Recebimento · Buscar por Chave](../protótipo/logistica/index.html#/inventario/wms-pro/S-52) | Prévia do inventário |
| WMS Pro | [S-53 · Recebimento · Importações NF-e](../protótipo/logistica/index.html#/inventario/wms-pro/S-53) | Prévia do inventário |
| WMS Pro | [S-54 · Docas · Avisos (ASN)](../protótipo/logistica/index.html#/inventario/wms-pro/S-54) | Prévia do inventário |
| WMS Pro | [S-56 · Estoque · Alocar](../protótipo/logistica/index.html#/inventario/wms-pro/S-56) | Prévia do inventário |
| WMS Pro | [S-57 · Estoque · Transferir](../protótipo/logistica/index.html#/inventario/wms-pro/S-57) | Prévia do inventário |
| WMS Pro | [S-58 · Estoque · Por Lote](../protótipo/logistica/index.html#/inventario/wms-pro/S-58) | Prévia do inventário |
| WMS Pro | [S-59 · Estoque · Movimentações](../protótipo/logistica/index.html#/inventario/wms-pro/S-59) | Prévia do inventário |
| WMS Pro | [S-60 · Estoque · Ressuprimento](../protótipo/logistica/index.html#/inventario/wms-pro/S-60) | Prévia do inventário |
| WMS Pro | [S-61 · Estoque · Ver detalhes (Lotes e Localizações)](../protótipo/logistica/index.html#/inventario/wms-pro/S-61) | Prévia do inventário |
| WMS Pro | [S-62 · Estoque · Ver Histórico](../protótipo/logistica/index.html#/inventario/wms-pro/S-62) | Prévia do inventário |
| WMS Pro | [S-64 · Pedidos · Importar planilha](../protótipo/logistica/index.html#/inventario/wms-pro/S-64) | Prévia do inventário |
| WMS Pro | [S-65 · Pedidos · Detalhes](../protótipo/logistica/index.html#/inventario/wms-pro/S-65) | Prévia do inventário |
| WMS Pro | [S-67 · Expedição · Ver detalhes](../protótipo/logistica/index.html#/inventario/wms-pro/S-67) | Prévia do inventário |
| WMS Pro | [S-69 · Inventário · Ver detalhes](../protótipo/logistica/index.html#/inventario/wms-pro/S-69) | Prévia do inventário |
| WMS Pro | [S-78 · Faturamento · Serviços e Movimentação](../protótipo/logistica/index.html#/inventario/wms-pro/S-78) | Atalho para [Faturamento de armazenagem](../protótipo/logistica/index.html#/faturamento) |
| WMS Pro | [S-80 · Relatórios · Extrato de Movimentação do Depositante](../protótipo/logistica/index.html#/inventario/wms-pro/S-80) | Prévia do inventário |
| WMS Pro | [S-81 · Relatórios · Agenda e Desempenho de Docas](../protótipo/logistica/index.html#/inventario/wms-pro/S-81) | Prévia do inventário |
| WMS Pro | [S-82 · Relatórios · Auditoria de Movimentos](../protótipo/logistica/index.html#/inventario/wms-pro/S-82) | Prévia do inventário |
| WMS Pro | [S-83 · Relatórios · Histórico da Foto do Estoque](../protótipo/logistica/index.html#/inventario/wms-pro/S-83) | Prévia do inventário |
| WMS Pro | [S-84 · Auditoria · Ver detalhes](../protótipo/logistica/index.html#/inventario/wms-pro/S-84) | Prévia do inventário |
| WMS Pro | [S-85 · Painel · Operador](../protótipo/logistica/index.html#/inventario/wms-pro/S-85) | Prévia do inventário |
| WMS Pro | [S-86 · Painel · Cliente (portal)](../protótipo/logistica/index.html#/inventario/wms-pro/S-86) | Prévia do inventário |
| WMS Pro | [S-87 · Estoque](../protótipo/logistica/index.html#/inventario/wms-pro/S-87) | Prévia do inventário |
| WMS Pro | [S-88 · Pedidos](../protótipo/logistica/index.html#/inventario/wms-pro/S-88) | Prévia do inventário |
| WMS Pro | [S-89 · Recebimento](../protótipo/logistica/index.html#/inventario/wms-pro/S-89) | Prévia do inventário |
| WMS Pro | [S-90 · Docas](../protótipo/logistica/index.html#/inventario/wms-pro/S-90) | Prévia do inventário |
| WMS Pro | [S-91 · Expedição](../protótipo/logistica/index.html#/inventario/wms-pro/S-91) | Prévia do inventário |
| WMS Pro | [S-92 · Faturamento](../protótipo/logistica/index.html#/inventario/wms-pro/S-92) | Prévia do inventário |
| WMS Pro | [S-93 · Relatórios do cliente](../protótipo/logistica/index.html#/inventario/wms-pro/S-93) | Prévia do inventário |

## Advocacia

### Telas operacionais

| Tela | Função disponível |
|---|---|---|
| [Histórico do escritório](../protótipo/advocacia/index.html#/historico) | Consultar eventos do escritório |

### Edição e exclusão condicionadas pela situação

| Cadastro | Situação elegível |
|---|---|
| [Processos](../protótipo/advocacia/index.html#/processos) | Em andamento |
| [Publicações](../protótipo/advocacia/index.html#/publicacoes) | Vinculada |
| [Agenda e prazos](../protótipo/advocacia/index.html#/agenda) | Pendente |
| [Honorários e cobrança](../protótipo/advocacia/index.html#/honorarios) | Em aberto |
| [Tarefas e solicitações](../protótipo/advocacia/index.html#/tarefas) | Pendente |
| [Equipe e convites](../protótipo/advocacia/index.html#/equipe) | Convite de teste |
| [Conversas do escritório](../protótipo/advocacia/index.html#/conversas) | Aberta |

### Prévias sem CRUD próprio

| Origem | Tela | Gestão de registros |
|---|---|---|
| ADVOCACIA (Fragasoft) | [P-01 · Entrada · ADVOCACIA](../protótipo/advocacia/index.html#/inventario/fragasoft/P-01) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-01 · Painel Principal](../protótipo/advocacia/index.html#/inventario/fragasoft/S-01) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-02 · Painel de Prazos e Audiências](../protótipo/advocacia/index.html#/inventario/fragasoft/S-02) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-03 · Custo da Hora do Escritório](../protótipo/advocacia/index.html#/inventario/fragasoft/S-03) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-04 · Processos e Casos](../protótipo/advocacia/index.html#/inventario/fragasoft/S-04) | Atalho para [Processos](../protótipo/advocacia/index.html#/processos) |
| ADVOCACIA (Fragasoft) | [S-05 · Prazos e Audiências](../protótipo/advocacia/index.html#/inventario/fragasoft/S-05) | Atalho para [Agenda e prazos](../protótipo/advocacia/index.html#/agenda) |
| ADVOCACIA (Fragasoft) | [S-06 · Atendimentos e Consultas](../protótipo/advocacia/index.html#/inventario/fragasoft/S-06) | Atalho para [Clientes e atendimentos](../protótipo/advocacia/index.html#/clientes) |
| ADVOCACIA (Fragasoft) | [S-07 · Honorários e Parcelas](../protótipo/advocacia/index.html#/inventario/fragasoft/S-07) | Atalho para [Honorários e cobrança](../protótipo/advocacia/index.html#/honorarios) |
| ADVOCACIA (Fragasoft) | [S-08 · Andamento em Link para o Cliente](../protótipo/advocacia/index.html#/inventario/fragasoft/S-08) | Atalho para [Processos](../protótipo/advocacia/index.html#/processos) |
| ADVOCACIA (Fragasoft) | [S-09 · Agenda e OS](../protótipo/advocacia/index.html#/inventario/fragasoft/S-09) | Atalho para [Agenda e prazos](../protótipo/advocacia/index.html#/agenda) |
| ADVOCACIA (Fragasoft) | [S-10 · Clientes](../protótipo/advocacia/index.html#/inventario/fragasoft/S-10) | Atalho para [Clientes e atendimentos](../protótipo/advocacia/index.html#/clientes) |
| ADVOCACIA (Fragasoft) | [S-12 · Funcionários](../protótipo/advocacia/index.html#/inventario/fragasoft/S-12) | Atalho para [Equipe e convites](../protótipo/advocacia/index.html#/equipe) |
| ADVOCACIA (Fragasoft) | [S-13 · Anexos](../protótipo/advocacia/index.html#/inventario/fragasoft/S-13) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-14 · Mapas e Rotas](../protótipo/advocacia/index.html#/inventario/fragasoft/S-14) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-15 · Otimização de Rotas](../protótipo/advocacia/index.html#/inventario/fragasoft/S-15) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-16 · Fechamento Mensal](../protótipo/advocacia/index.html#/inventario/fragasoft/S-16) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-17 · Cobrança](../protótipo/advocacia/index.html#/inventario/fragasoft/S-17) | Atalho para [Honorários e cobrança](../protótipo/advocacia/index.html#/honorarios) |
| ADVOCACIA (Fragasoft) | [S-18 · Contas a Receber](../protótipo/advocacia/index.html#/inventario/fragasoft/S-18) | Atalho para [Honorários e cobrança](../protótipo/advocacia/index.html#/honorarios) |
| ADVOCACIA (Fragasoft) | [S-21 · Notas Fiscais](../protótipo/advocacia/index.html#/inventario/fragasoft/S-21) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-22 · Relatórios](../protótipo/advocacia/index.html#/inventario/fragasoft/S-22) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-23 · Usuários](../protótipo/advocacia/index.html#/inventario/fragasoft/S-23) | Atalho para [Equipe e convites](../protótipo/advocacia/index.html#/equipe) |
| ADVOCACIA (Fragasoft) | [S-24 · Dados sensíveis](../protótipo/advocacia/index.html#/inventario/fragasoft/S-24) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-25 · Suporte](../protótipo/advocacia/index.html#/inventario/fragasoft/S-25) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-26 · Meus Dados](../protótipo/advocacia/index.html#/inventario/fragasoft/S-26) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-27 · Minha assinatura](../protótipo/advocacia/index.html#/inventario/fragasoft/S-27) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-55 · Fechamento Mensal · Documentos](../protótipo/advocacia/index.html#/inventario/fragasoft/S-55) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-56 · Fechamento Mensal · Lançamentos](../protótipo/advocacia/index.html#/inventario/fragasoft/S-56) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-57 · Fechamento Mensal · Contas](../protótipo/advocacia/index.html#/inventario/fragasoft/S-57) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-58 · Fechamento Mensal · Planilhas](../protótipo/advocacia/index.html#/inventario/fragasoft/S-58) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-59 · Fechamento Mensal · Config](../protótipo/advocacia/index.html#/inventario/fragasoft/S-59) | Prévia do inventário |
| ADVOCACIA (Fragasoft) | [S-60 · Notas Fiscais · Config. Fiscal](../protótipo/advocacia/index.html#/inventario/fragasoft/S-60) | Prévia do inventário |
| Judite | [P-01 · Acesso público à demonstração](../protótipo/advocacia/index.html#/inventario/judite/P-01) | Prévia do inventário |
| Judite | [S-01 · Chat do escritório demonstrativo](../protótipo/advocacia/index.html#/inventario/judite/S-01) | Prévia do inventário |
| Judite | [S-02 · Judite](../protótipo/advocacia/index.html#/inventario/judite/S-02) | Prévia do inventário |
| Judite | [S-03 · Nova conversa](../protótipo/advocacia/index.html#/inventario/judite/S-03) | Atalho para [Conversas do escritório](../protótipo/advocacia/index.html#/conversas) |
| Judite | [S-04 · Visão geral](../protótipo/advocacia/index.html#/inventario/judite/S-04) | Prévia do inventário |
| Judite | [S-05 · Caixa de entrada 4](../protótipo/advocacia/index.html#/inventario/judite/S-05) | Prévia do inventário |
| Judite | [S-06 · J Jardim Azul · acompanhamento](../protótipo/advocacia/index.html#/inventario/judite/S-06) | Prévia do inventário |
| Judite | [S-07 · Novo chat em Jardim Azul · acompanhamento](../protótipo/advocacia/index.html#/inventario/judite/S-07) | Atalho para [Conversas do escritório](../protótipo/advocacia/index.html#/conversas) |
| Judite | [S-08 · V Vila Serena · organização de documentos](../protótipo/advocacia/index.html#/inventario/judite/S-08) | Prévia do inventário |
| Judite | [S-09 · Novo chat em Vila Serena · organização de documentos](../protótipo/advocacia/index.html#/inventario/judite/S-09) | Atalho para [Conversas do escritório](../protótipo/advocacia/index.html#/conversas) |
| Judite | [S-10 · A Ateliê Caminho das Flores · contrato](../protótipo/advocacia/index.html#/inventario/judite/S-10) | Prévia do inventário |
| Judite | [S-11 · Novo chat em Ateliê Caminho das Flores · contrato](../protótipo/advocacia/index.html#/inventario/judite/S-11) | Atalho para [Conversas do escritório](../protótipo/advocacia/index.html#/conversas) |
| Judite | [S-12 · Todos os projetos](../protótipo/advocacia/index.html#/inventario/judite/S-12) | Prévia do inventário |
| Judite | [S-13 · Agentes](../protótipo/advocacia/index.html#/inventario/judite/S-13) | Prévia do inventário |
| Judite | [S-14 · Workflows](../protótipo/advocacia/index.html#/inventario/judite/S-14) | Prévia do inventário |
| Judite | [S-15 · Rotinas](../protótipo/advocacia/index.html#/inventario/judite/S-15) | Prévia do inventário |
| Judite | [S-16 · Datasets](../protótipo/advocacia/index.html#/inventario/judite/S-16) | Prévia do inventário |
| Judite | [S-17 · Apps](../protótipo/advocacia/index.html#/inventario/judite/S-17) | Prévia do inventário |
| Judite | [S-18 · Bases de conhecimento](../protótipo/advocacia/index.html#/inventario/judite/S-18) | Prévia do inventário |
| Judite | [S-19 · Tabelas](../protótipo/advocacia/index.html#/inventario/judite/S-19) | Prévia do inventário |
| Judite | [S-20 · Skills](../protótipo/advocacia/index.html#/inventario/judite/S-20) | Prévia do inventário |
| Judite | [S-21 · Contexto](../protótipo/advocacia/index.html#/inventario/judite/S-21) | Prévia do inventário |
| Judite | [S-22 · Documentos](../protótipo/advocacia/index.html#/inventario/judite/S-22) | Prévia do inventário |
| Judite | [S-23 · Processos e publicações](../protótipo/advocacia/index.html#/inventario/judite/S-23) | Prévia do inventário |
| Judite | [S-24 · a conversa sobre a audiência](../protótipo/advocacia/index.html#/inventario/judite/S-24) | Prévia do inventário |
| Judite | [S-25 · a triagem de um cliente](../protótipo/advocacia/index.html#/inventario/judite/S-25) | Prévia do inventário |
| Judite | [S-26 · o CRM por etapa](../protótipo/advocacia/index.html#/inventario/judite/S-26) | Prévia do inventário |
| Judite | [S-27 · minuta do ateliê](../protótipo/advocacia/index.html#/inventario/judite/S-27) | Prévia do inventário |
| Judite | [S-28 · o resumo semanal](../protótipo/advocacia/index.html#/inventario/judite/S-28) | Prévia do inventário |
| Judite | [S-29 · carteira por situação](../protótipo/advocacia/index.html#/inventario/judite/S-29) | Prévia do inventário |
| Judite | [S-30 · a revisão humana em ação](../protótipo/advocacia/index.html#/inventario/judite/S-30) | Prévia do inventário |
| Judite | [S-31 · Execuções](../protótipo/advocacia/index.html#/inventario/judite/S-31) | Prévia do inventário |
| Judite | [S-32 · Abrir Clientes](../protótipo/advocacia/index.html#/inventario/judite/S-32) | Prévia do inventário |
| Painel Adv | [P-01 · Entrada da demonstração](../protótipo/advocacia/index.html#/inventario/painel-adv/P-01) | Prévia do inventário |
| Painel Adv | [S-01 · Dashboard do Escritório](../protótipo/advocacia/index.html#/inventario/painel-adv/S-01) | Prévia do inventário |
| Painel Adv | [S-02 · Processos](../protótipo/advocacia/index.html#/inventario/painel-adv/S-02) | Prévia do inventário |
| Painel Adv | [S-03 · Clientes](../protótipo/advocacia/index.html#/inventario/painel-adv/S-03) | Prévia do inventário |
| Painel Adv | [S-04 · Acompanhamento](../protótipo/advocacia/index.html#/inventario/painel-adv/S-04) | Prévia do inventário |
| Painel Adv | [S-05 · Publicação](../protótipo/advocacia/index.html#/inventario/painel-adv/S-05) | Prévia do inventário |
| Painel Adv | [S-06 · Financeiro](../protótipo/advocacia/index.html#/inventario/painel-adv/S-06) | Prévia do inventário |
| Painel Adv | [S-07 · Avisos](../protótipo/advocacia/index.html#/inventario/painel-adv/S-07) | Prévia do inventário |
| Painel Adv | [S-08 · Assistentes](../protótipo/advocacia/index.html#/inventario/painel-adv/S-08) | Prévia do inventário |
| Painel Adv | [S-09 · Aprovações](../protótipo/advocacia/index.html#/inventario/painel-adv/S-09) | Prévia do inventário |
| Painel Adv | [S-10 · Advogados](../protótipo/advocacia/index.html#/inventario/painel-adv/S-10) | Prévia do inventário |
| Painel Adv | [S-11 · Solicitações 1](../protótipo/advocacia/index.html#/inventario/painel-adv/S-11) | Prévia do inventário |
| Painel Adv | [S-12 · Pesquisar Terceiros](../protótipo/advocacia/index.html#/inventario/painel-adv/S-12) | Prévia do inventário |
| Painel Adv | [S-13 · Dúvidas](../protótipo/advocacia/index.html#/inventario/painel-adv/S-13) | Prévia do inventário |
| Painel Adv | [S-14 · Processos · Novo Processo](../protótipo/advocacia/index.html#/inventario/painel-adv/S-14) | Atalho para [Processos](../protótipo/advocacia/index.html#/processos) |
| Painel Adv | [S-15 · Processos · Pesquisar](../protótipo/advocacia/index.html#/inventario/painel-adv/S-15) | Prévia do inventário |
| Painel Adv | [S-16 · Processos · Importar Processos](../protótipo/advocacia/index.html#/inventario/painel-adv/S-16) | Prévia do inventário |
| Painel Adv | [S-18 · Clientes · Abrir](../protótipo/advocacia/index.html#/inventario/painel-adv/S-18) | Atalho para [Clientes e atendimentos](../protótipo/advocacia/index.html#/clientes) |
| Painel Adv | [S-21 · Solicitações 1 · Associados 1](../protótipo/advocacia/index.html#/inventario/painel-adv/S-21) | Prévia do inventário |
| Painel Adv | [S-22 · Pesquisar Terceiros · Diário Oficial](../protótipo/advocacia/index.html#/inventario/painel-adv/S-22) | Prévia do inventário |
| Painel Adv | [S-23 · Pesquisar Terceiros · Veículos](../protótipo/advocacia/index.html#/inventario/painel-adv/S-23) | Prévia do inventário |

## Contabilidade

### Telas operacionais

| Tela | Função disponível |
|---|---|---|
| [Razão](../protótipo/contabilidade/index.html#/razao) | Consultar lançamentos por conta |
| [Balancete](../protótipo/contabilidade/index.html#/balancete) | Consultar saldos contábeis |
| [DRE](../protótipo/contabilidade/index.html#/dre) | Consultar o resultado do exercício |
| [Diário](../protótipo/contabilidade/index.html#/diario) | Consultar lançamentos por data |

### Edição e exclusão condicionadas pela situação

| Cadastro | Situação elegível |
|---|---|
| [Contas a pagar e receber](../protótipo/contabilidade/index.html#/financeiro) | Em aberto |
| [Conciliação bancária](../protótipo/contabilidade/index.html#/conciliacao) | Pendente |
| [Obrigações e calendário](../protótipo/contabilidade/index.html#/obrigacoes) | Pendente |
| [Rotinas de SPED](../protótipo/contabilidade/index.html#/sped) | Rascunho |

### Prévias sem CRUD próprio

| Origem | Tela | Gestão de registros |
|---|---|---|
| DotCompany Contador | [P-01 · Entrada da solução Contabilidade](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/P-01) | Prévia do inventário |
| DotCompany Contador | [S-01 · Meu Contador](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-01) | Prévia do inventário |
| DotCompany Contador | [S-02 · Dashboard](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-02) | Prévia do inventário |
| DotCompany Contador | [S-03 · Empresas Clientes](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-03) | Prévia do inventário |
| DotCompany Contador | [S-05 · Convites Pendentes](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-05) | Prévia do inventário |
| DotCompany Contador | [S-06 · Importar clientes por planilha](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-06) | Prévia do inventário |
| DotCompany Contador | [S-07 · Mensagens](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-07) | Prévia do inventário |
| DotCompany Contador | [S-08 · Demonstração de resultado (DRE)](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-08) | Prévia do inventário |
| DotCompany Contador | [S-09 · Lançamentos](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-09) | Prévia do inventário |
| DotCompany Contador | [S-10 · Balancete](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-10) | Prévia do inventário |
| DotCompany Contador | [S-11 · Plano de Contas](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-11) | Prévia do inventário |
| DotCompany Contador | [S-12 · Saúde Fiscal](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-12) | Prévia do inventário |
| DotCompany Contador | [S-13 · NFS-e Rápida](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-13) | Prévia do inventário |
| DotCompany Contador | [S-14 · Pendências para emitir nota](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-14) | Prévia do inventário |
| DotCompany Contador | [S-15 · Calendário Fiscal](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-15) | Prévia do inventário |
| DotCompany Contador | [S-16 · Previsão da minha fatura](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-16) | Prévia do inventário |
| DotCompany Contador | [S-17 · Convidar meu contador](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-17) | Prévia do inventário |
| DotCompany Contador | [S-18 · Mapa de serviços (EFD-Reinf)](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-18) | Prévia do inventário |
| DotCompany Contador | [S-19 · Plano de Contas](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-19) | Prévia do inventário |
| DotCompany Contador | [S-20 · Lançamentos](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-20) | Prévia do inventário |
| DotCompany Contador | [S-21 · Balancete](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-21) | Prévia do inventário |
| DotCompany Contador | [S-22 · DRE](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-22) | Prévia do inventário |
| DotCompany Contador | [S-23 · ECD](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-23) | Prévia do inventário |
| DotCompany Contador | [S-24 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-24) | Prévia do inventário |
| DotCompany Contador | [S-25 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-25) | Prévia do inventário |
| DotCompany Contador | [S-26 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-26) | Prévia do inventário |
| DotCompany Contador | [S-27 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-27) | Prévia do inventário |
| DotCompany Contador | [S-28 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-28) | Prévia do inventário |
| DotCompany Contador | [S-29 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-29) | Prévia do inventário |
| DotCompany Contador | [S-30 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-30) | Prévia do inventário |
| DotCompany Contador | [S-31 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-31) | Prévia do inventário |
| DotCompany Contador | [S-32 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-32) | Prévia do inventário |
| DotCompany Contador | [S-33 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-33) | Prévia do inventário |
| DotCompany Contador | [S-34 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-34) | Prévia do inventário |
| DotCompany Contador | [S-35 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-35) | Prévia do inventário |
| DotCompany Contador | [S-36 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-36) | Prévia do inventário |
| DotCompany Contador | [S-37 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-37) | Prévia do inventário |
| DotCompany Contador | [S-38 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-38) | Prévia do inventário |
| DotCompany Contador | [S-39 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-39) | Prévia do inventário |
| DotCompany Contador | [S-40 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-40) | Prévia do inventário |
| DotCompany Contador | [S-41 · Razão](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-41) | Prévia do inventário |
| DotCompany Contador | [S-42 · Balancete](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-42) | Prévia do inventário |
| DotCompany Contador | [S-43 · 100 NF-e](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-43) | Prévia do inventário |
| DotCompany Contador | [S-44 · Balancete](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-44) | Prévia do inventário |
| DotCompany Contador | [S-45 · 100 NF-e](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-45) | Prévia do inventário |
| DotCompany Contador | [S-46 · Balancete](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-46) | Prévia do inventário |
| DotCompany Contador | [S-47 · Balancete](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-47) | Prévia do inventário |
| DotCompany Contador | [S-48 · Balancete](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-48) | Prévia do inventário |
| DotCompany Contador | [S-49 · 100 NF-e](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-49) | Prévia do inventário |
| DotCompany Contador | [S-50 · Balancete](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-50) | Prévia do inventário |
| DotCompany Contador | [S-51 · 99 NF-e](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-51) | Prévia do inventário |
| DotCompany Contador | [S-52 · Balancete](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-52) | Prévia do inventário |
| DotCompany Contador | [S-53 · 100 NF-e](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-53) | Prévia do inventário |
| DotCompany Contador | [S-54 · Plano de Contas](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-54) | Prévia do inventário |
| DotCompany Contador | [S-55 · DRE](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-55) | Prévia do inventário |
| DotCompany Contador | [S-56 · ECD](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-56) | Prévia do inventário |
| DotCompany Contador | [S-57 · Plano de Contas](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-57) | Prévia do inventário |
| DotCompany Contador | [S-58 · DRE](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-58) | Prévia do inventário |
| DotCompany Contador | [S-59 · ECD](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-59) | Prévia do inventário |
| DotCompany Contador | [S-60 · Plano de Contas](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-60) | Prévia do inventário |
| DotCompany Contador | [S-61 · Lançamentos](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-61) | Prévia do inventário |
| DotCompany Contador | [S-62 · DRE](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-62) | Prévia do inventário |
| DotCompany Contador | [S-63 · ECD](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-63) | Prévia do inventário |
| DotCompany Contador | [S-64 · Plano de Contas](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-64) | Prévia do inventário |
| DotCompany Contador | [S-65 · Contador](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-65) | Prévia do inventário |
| DotCompany Contador | [S-66 · Dashboard do contador](../protótipo/contabilidade/index.html#/inventario/dotcompany-contador/S-66) | Prévia do inventário |
| FullContab | [P-01 · Cadastro de escritório](../protótipo/contabilidade/index.html#/inventario/fullcontab/P-01) | Prévia do inventário |
| FullContab | [S-01 · Guia do modo Demo](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-01) | Prévia do inventário |
| FullContab | [S-02 · Dashboard](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-02) | Prévia do inventário |
| FullContab | [S-03 · Empresas](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-03) | Prévia do inventário |
| FullContab | [S-04 · Lançamentos](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-04) | Prévia do inventário |
| FullContab | [S-05 · Relatórios](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-05) | Prévia do inventário |
| FullContab | [S-06 · Obrigações](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-06) | Prévia do inventário |
| FullContab | [S-07 · Documentos](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-07) | Prévia do inventário |
| FullContab | [S-09 · Centros de Custo](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-09) | Atalho para [Centros de custo](../protótipo/contabilidade/index.html#/centros) |
| FullContab | [S-10 · Contas a Pagar](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-10) | Prévia do inventário |
| FullContab | [S-11 · Contas a Receber](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-11) | Prévia do inventário |
| FullContab | [S-13 · Conciliação](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-13) | Prévia do inventário |
| FullContab | [S-14 · Notas Fiscais](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-14) | Atalho para [Notas e caixa fiscal](../protótipo/contabilidade/index.html#/fiscal) |
| FullContab | [S-15 · Impostos](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-15) | Prévia do inventário |
| FullContab | [S-16 · Funcionários](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-16) | Prévia do inventário |
| FullContab | [S-17 · Folha Pagamento](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-17) | Prévia do inventário |
| FullContab | [S-18 · Ativo Imobilizado](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-18) | Prévia do inventário |
| FullContab | [S-19 · Provisões](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-19) | Prévia do inventário |
| FullContab | [S-20 · Encerramento](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-20) | Prévia do inventário |
| FullContab | [S-21 · SPED](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-21) | Prévia do inventário |
| FullContab | [S-22 · Agenda](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-22) | Atalho para [Obrigações e calendário](../protótipo/contabilidade/index.html#/obrigacoes) |
| FullContab | [S-23 · Meus chamados](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-23) | Prévia do inventário |
| FullContab | [S-25 · Registrar problema](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-25) | Prévia do inventário |
| FullContab | [S-27 · Lançamentos · Ver Detalhes](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-27) | Prévia do inventário |
| FullContab | [S-29 · Documentos · Enviar Documento](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-29) | Atalho para [Documentos contábeis](../protótipo/contabilidade/index.html#/documentos) |
| FullContab | [S-33 · Conciliação · Importar Extrato](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-33) | Prévia do inventário |
| FullContab | [S-38 · Configurações · Escritório](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-38) | Prévia do inventário |
| FullContab | [S-39 · Configurações · Segurança](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-39) | Prévia do inventário |
| FullContab | [S-40 · Configurações · Backups](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-40) | Prévia do inventário |
| FullContab | [S-41 · Configurações · Plano de Contas](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-41) | Atalho para [Plano de contas](../protótipo/contabilidade/index.html#/contas) |
| FullContab | [S-42 · Configurações · Sistema](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-42) | Prévia do inventário |
| FullContab | [S-44 · Relatórios · Balancete](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-44) | Prévia do inventário |
| FullContab | [S-45 · Relatórios · DRE](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-45) | Prévia do inventário |
| FullContab | [S-46 · Relatórios · Balanço Patrimonial](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-46) | Prévia do inventário |
| FullContab | [S-47 · Relatórios · Livro Diário](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-47) | Prévia do inventário |
| FullContab | [S-48 · Relatórios · Livro Razão](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-48) | Prévia do inventário |
| FullContab | [S-49 · Relatórios · Impostos](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-49) | Prévia do inventário |
| FullContab | [S-50 · Conciliação · Lançamento Manual](../protótipo/contabilidade/index.html#/inventario/fullcontab/S-50) | Prévia do inventário |
| Orizon Gestão | [P-01 · Acesso à plataforma](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/P-01) | Prévia do inventário |
| Orizon Gestão | [P-02 · Seleção da demonstração](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/P-02) | Prévia do inventário |
| Orizon Gestão | [P-03 · Entrada do portal contábil](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/P-03) | Prévia do inventário |
| Orizon Gestão | [S-01 · Painel demonstrativo](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-01) | Prévia do inventário |
| Orizon Gestão | [S-02 · Notas + financeiro](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-02) | Prévia do inventário |
| Orizon Gestão | [S-03 · Painel Geral · Notas + financeiro](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-03) | Prévia do inventário |
| Orizon Gestão | [S-04 · Menu · Central Inteligente](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-04) | Prévia do inventário |
| Orizon Gestão | [S-05 · Menu · Contábil](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-05) | Prévia do inventário |
| Orizon Gestão | [S-06 · Menu · Cadastros](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-06) | Prévia do inventário |
| Orizon Gestão | [S-07 · Menu · Administração](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-07) | Prévia do inventário |
| Orizon Gestão | [S-08 · Fiscal](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-08) | Prévia do inventário |
| Orizon Gestão | [S-09 · Financeiro](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-09) | Prévia do inventário |
| Orizon Gestão | [S-10 · Contábil · Demonstrativos contábeis](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-10) | Prévia do inventário |
| Orizon Gestão | [S-11 · Contábil · Relatórios](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-11) | Prévia do inventário |
| Orizon Gestão | [S-13 · Cadastros · Empresas (Emitentes)](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-13) | Prévia do inventário |
| Orizon Gestão | [S-15 · Administração · Plano e assinatura](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-15) | Prévia do inventário |
| Orizon Gestão | [S-16 · Caixa Fiscal](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-16) | Prévia do inventário |
| Orizon Gestão | [S-17 · Assistente de emissão](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-17) | Prévia do inventário |
| Orizon Gestão | [S-18 · Encontro de Contas](../protótipo/contabilidade/index.html#/inventario/orizon-gestao/S-18) | Prévia do inventário |

## Recarga de veículos elétricos

### Telas operacionais

| Tela | Função disponível |
|---|---|---|
| [Mapa da rede](../protótipo/recarga/index.html#/mapa-rede) | Localizar estações |
| [Sessões de recarga](../protótipo/recarga/index.html#/sessoes) | Iniciar, pausar, retomar e encerrar sessões |
| [Monitoramento da rede](../protótipo/recarga/index.html#/operacao) | Consultar o estado dos conectores |
| [Transações e pagamentos](../protótipo/recarga/index.html#/transacoes) | Consultar transações e pagamentos |
| [Carteira de demonstração](../protótipo/recarga/index.html#/carteira) | Adicionar e consultar créditos |
| [Relatório de consumo e receitas](../protótipo/recarga/index.html#/relatorio) | Consultar consumo e receitas |

### Edição e exclusão condicionadas pela situação

| Cadastro | Situação elegível |
|---|---|
| [Carregadores e conectores](../protótipo/recarga/index.html#/conectores) | Disponível, Em manutenção |
| [Faturas da rede](../protótipo/recarga/index.html#/faturas) | Em aberto |

### Prévias sem CRUD próprio

| Origem | Tela | Gestão de registros |
|---|---|---|
| AGL Recarga | [P-01 · Entrada web](../protótipo/recarga/index.html#/inventario/agl-recarga/P-01) | Prévia do inventário |
| AGL Recarga | [S-01 · Histórico de sessões](../protótipo/recarga/index.html#/inventario/agl-recarga/S-01) | Prévia do inventário |
| AGL Recarga | [S-02 · Status dos Carregadores](../protótipo/recarga/index.html#/inventario/agl-recarga/S-02) | Prévia do inventário |
| AGL Recarga | [S-03 · Dashboard](../protótipo/recarga/index.html#/inventario/agl-recarga/S-03) | Prévia do inventário |
| AGL Recarga | [S-04 · Usuários](../protótipo/recarga/index.html#/inventario/agl-recarga/S-04) | Prévia do inventário |
| AGL Recarga | [S-05 · Recarga+](../protótipo/recarga/index.html#/inventario/agl-recarga/S-05) | Prévia do inventário |
| AGL Recarga | [S-06 · Sala VIP](../protótipo/recarga/index.html#/inventario/agl-recarga/S-06) | Prévia do inventário |
| AGL Recarga | [S-07 · Configurações](../protótipo/recarga/index.html#/inventario/agl-recarga/S-07) | Prévia do inventário |
| AGL Recarga | [S-08 · Dashboard · Composição da receita](../protótipo/recarga/index.html#/inventario/agl-recarga/S-08) | Prévia do inventário |
| AGL Recarga | [S-09 · Sala VIP · Usuários](../protótipo/recarga/index.html#/inventario/agl-recarga/S-09) | Prévia do inventário |
| AGL Recarga | [S-10 · Seleção de conectores e tarifa](../protótipo/recarga/index.html#/inventario/agl-recarga/S-10) | Prévia do inventário |
| Apostol CSMS (ChargeMeCar) | [P-01 · Entrada · driver](../protótipo/recarga/index.html#/inventario/apostol-csms/P-01) | Prévia do inventário |
| Apostol CSMS (ChargeMeCar) | [S-01 · Mapa do motorista](../protótipo/recarga/index.html#/inventario/apostol-csms/S-01) | Prévia do inventário |
| Apostol CSMS (ChargeMeCar) | [S-02 · Sessions](../protótipo/recarga/index.html#/inventario/apostol-csms/S-02) | Prévia do inventário |
| Apostol CSMS (ChargeMeCar) | [S-03 · Wallet](../protótipo/recarga/index.html#/inventario/apostol-csms/S-03) | Prévia do inventário |
| Apostol CSMS (ChargeMeCar) | [S-04 · Invoices](../protótipo/recarga/index.html#/inventario/apostol-csms/S-04) | Prévia do inventário |
| Apostol CSMS (ChargeMeCar) | [S-05 · Payments](../protótipo/recarga/index.html#/inventario/apostol-csms/S-05) | Prévia do inventário |
| Apostol CSMS (ChargeMeCar) | [S-06 · Profile](../protótipo/recarga/index.html#/inventario/apostol-csms/S-06) | Prévia do inventário |
| Apostol CSMS (ChargeMeCar) | [S-07 · Mapa · Tipo de conector](../protótipo/recarga/index.html#/inventario/apostol-csms/S-07) | Prévia do inventário |
| LinkChargeHub | [P-01 · Login público da demonstração](../protótipo/recarga/index.html#/inventario/linkchargehub/P-01) | Prévia do inventário |
| LinkChargeHub | [S-01 · Painel demonstrativo](../protótipo/recarga/index.html#/inventario/linkchargehub/S-01) | Prévia do inventário |
| LinkChargeHub | [S-02 · Site Monitoring](../protótipo/recarga/index.html#/inventario/linkchargehub/S-02) | Prévia do inventário |
| LinkChargeHub | [S-03 · Charging Orders](../protótipo/recarga/index.html#/inventario/linkchargehub/S-03) | Atalho para [Sessões de recarga](../protótipo/recarga/index.html#/sessoes) |
| LinkChargeHub | [S-04 · Coupon List](../protótipo/recarga/index.html#/inventario/linkchargehub/S-04) | Atalho para [Cupons e vouchers](../protótipo/recarga/index.html#/cupons) |
| LinkChargeHub | [S-05 · Issue Records](../protótipo/recarga/index.html#/inventario/linkchargehub/S-05) | Prévia do inventário |
| LinkChargeHub | [S-07 · Users · User Management](../protótipo/recarga/index.html#/inventario/linkchargehub/S-07) | Atalho para [Motoristas e grupos](../protótipo/recarga/index.html#/motoristas) |
| LinkChargeHub | [S-09 · Withdrawal Requests](../protótipo/recarga/index.html#/inventario/linkchargehub/S-09) | Prévia do inventário |
| LinkChargeHub | [S-10 · Models](../protótipo/recarga/index.html#/inventario/linkchargehub/S-10) | Prévia do inventário |
| LinkChargeHub | [S-11 · Stations](../protótipo/recarga/index.html#/inventario/linkchargehub/S-11) | Atalho para [Estações](../protótipo/recarga/index.html#/estacoes) |
| LinkChargeHub | [S-13 · Connectors](../protótipo/recarga/index.html#/inventario/linkchargehub/S-13) | Atalho para [Carregadores e conectores](../protótipo/recarga/index.html#/conectores) |
| LinkChargeHub | [S-16 · Feedback](../protótipo/recarga/index.html#/inventario/linkchargehub/S-16) | Prévia do inventário |
| LinkChargeHub | [S-18 · Platform Guide](../protótipo/recarga/index.html#/inventario/linkchargehub/S-18) | Prévia do inventário |
| LinkChargeHub | [S-19 · Device Integration Guide](../protótipo/recarga/index.html#/inventario/linkchargehub/S-19) | Prévia do inventário |
| LinkChargeHub | [S-20 · Charging Transactions](../protótipo/recarga/index.html#/inventario/linkchargehub/S-20) | Prévia do inventário |
| LinkChargeHub | [S-21 · Search Charging Records](../protótipo/recarga/index.html#/inventario/linkchargehub/S-21) | Prévia do inventário |
| LinkChargeHub | [S-22 · Top-up Orders](../protótipo/recarga/index.html#/inventario/linkchargehub/S-22) | Prévia do inventário |
| LinkChargeHub | [S-23 · Transaction Details](../protótipo/recarga/index.html#/inventario/linkchargehub/S-23) | Prévia do inventário |
| LinkChargeHub | [S-24 · Operating Revenue](../protótipo/recarga/index.html#/inventario/linkchargehub/S-24) | Prévia do inventário |
| LinkChargeHub | [S-25 · Financial Overview](../protótipo/recarga/index.html#/inventario/linkchargehub/S-25) | Prévia do inventário |
| LinkChargeHub | [S-26 · Station Statistics](../protótipo/recarga/index.html#/inventario/linkchargehub/S-26) | Prévia do inventário |

## Busca de editais

### Telas operacionais

| Tela | Função disponível |
|---|---|---|
| [Editais e avisos](../protótipo/editais/index.html#/editais) | Consultar editais e avisos |
| [Atas de registro de preços](../protótipo/editais/index.html#/atas) | Consultar atas de registro de preços |
| [Contratos](../protótipo/editais/index.html#/contratos) | Consultar contratos |
| [Sessões públicas](../protótipo/editais/index.html#/sessoes) | Consultar sessões públicas |

### Prévias sem CRUD próprio

| Origem | Tela | Gestão de registros |
|---|---|---|
| Compras.gov.br | [P-01 · Consulta detalhada](../protótipo/editais/index.html#/inventario/compras-gov-br/P-01) | Prévia do inventário |
| Compras.gov.br | [S-01 · Avisos de licitações do dia](../protótipo/editais/index.html#/inventario/compras-gov-br/S-01) | Prévia do inventário |
| Compras.gov.br | [S-02 · Filtros de avisos](../protótipo/editais/index.html#/inventario/compras-gov-br/S-02) | Prévia do inventário |
| Compras.gov.br | [S-03 · Pesquisa textual de editais](../protótipo/editais/index.html#/inventario/compras-gov-br/S-03) | Prévia do inventário |
| Compras.gov.br | [S-04 · Pesquisa textual · Opções avançadas](../protótipo/editais/index.html#/inventario/compras-gov-br/S-04) | Prévia do inventário |
| Compras.gov.br | [S-05 · Resultado de licitações · Filtros de UF e órgão](../protótipo/editais/index.html#/inventario/compras-gov-br/S-05) | Prévia do inventário |
| Compras.gov.br | [S-06 · Sessão pública · Critérios](../protótipo/editais/index.html#/inventario/compras-gov-br/S-06) | Prévia do inventário |
| Compras.gov.br | [S-07 · Ata da sessão · Identificador](../protótipo/editais/index.html#/inventario/compras-gov-br/S-07) | Prévia do inventário |
| Compras.gov.br | [S-08 · Resultado de pesquisa textual](../protótipo/editais/index.html#/inventario/compras-gov-br/S-08) | Prévia do inventário |
| Portal Nacional de Contratações Públicas (PNCP) | [P-01 · Apresentação do PNCP](../protótipo/editais/index.html#/inventario/pncp/P-01) | Prévia do inventário |
| Portal Nacional de Contratações Públicas (PNCP) | [P-02 · Tentativa de abrir o detalhe do edital · Carregamento](../protótipo/editais/index.html#/inventario/pncp/P-02) | Prévia do inventário |
| Portal Nacional de Contratações Públicas (PNCP) | [S-01 · Editais e avisos · Pesquisa pública](../protótipo/editais/index.html#/inventario/pncp/S-01) | Prévia do inventário |
| Portal Nacional de Contratações Públicas (PNCP) | [S-02 · Editais encerrados · Pesquisa por palavra-chave](../protótipo/editais/index.html#/inventario/pncp/S-02) | Prévia do inventário |
| Portal Nacional de Contratações Públicas (PNCP) | [S-03 · Editais e avisos · Filtros avançados](../protótipo/editais/index.html#/inventario/pncp/S-03) | Prévia do inventário |
| Portal Nacional de Contratações Públicas (PNCP) | [S-04 · Editais e avisos · Esferas](../protótipo/editais/index.html#/inventario/pncp/S-04) | Prévia do inventário |
| Portal Nacional de Contratações Públicas (PNCP) | [S-05 · Editais e avisos · Modalidades](../protótipo/editais/index.html#/inventario/pncp/S-05) | Prévia do inventário |
| Portal Nacional de Contratações Públicas (PNCP) | [S-06 · Atas de Registro de Preços · Pesquisa](../protótipo/editais/index.html#/inventario/pncp/S-06) | Prévia do inventário |
| Portal Nacional de Contratações Públicas (PNCP) | [S-07 · Contratos · Pesquisa](../protótipo/editais/index.html#/inventario/pncp/S-07) | Prévia do inventário |
| Portal de Compras Públicas | [S-01 · Pesquisa · UF](../protótipo/editais/index.html#/inventario/portal-de-compras-publicas/S-01) | Prévia do inventário |
| Portal de Compras Públicas | [S-02 · Busca avançada](../protótipo/editais/index.html#/inventario/portal-de-compras-publicas/S-02) | Prévia do inventário |
| Portal de Compras Públicas | [S-03 · Ordenação de resultados](../protótipo/editais/index.html#/inventario/portal-de-compras-publicas/S-03) | Prévia do inventário |
| Portal de Compras Públicas | [S-04 · Processos exclusivos para ME](../protótipo/editais/index.html#/inventario/portal-de-compras-publicas/S-04) | Prévia do inventário |
| Portal de Compras Públicas | [S-05 · Filtro de baixa concorrência](../protótipo/editais/index.html#/inventario/portal-de-compras-publicas/S-05) | Prévia do inventário |
| Portal de Compras Públicas | [S-06 · Detalhe de processo de exemplo](../protótipo/editais/index.html#/inventario/portal-de-compras-publicas/S-06) | Prévia do inventário |
| Portal de Compras Públicas | [S-07 · Busca avançada · Status](../protótipo/editais/index.html#/inventario/portal-de-compras-publicas/S-07) | Prévia do inventário |
| Portal de Compras Públicas | [S-08 · Busca avançada · Período](../protótipo/editais/index.html#/inventario/portal-de-compras-publicas/S-08) | Prévia do inventário |
| Portal de Compras Públicas | [S-09 · Busca por objeto](../protótipo/editais/index.html#/inventario/portal-de-compras-publicas/S-09) | Prévia do inventário |
| Portal de Compras Públicas | [S-10 · Processo de obras · Gramado](../protótipo/editais/index.html#/inventario/portal-de-compras-publicas/S-10) | Prévia do inventário |

## Videoconferência corporativa

### Telas operacionais

| Tela | Função disponível |
|---|---|---|
| [Participar de uma reunião](../protótipo/videoconferencia/index.html#/participar) | Selecionar uma reunião e entrar na sala |
| [Preferências de áudio e vídeo](../protótipo/videoconferencia/index.html#/preferencias) | Atualizar preferências de dispositivos |

### Edição e exclusão condicionadas pela situação

| Cadastro | Situação elegível |
|---|---|
| [Reuniões](../protótipo/videoconferencia/index.html#/reunioes) | Aberta e sem atividade na sala |

### Prévias sem CRUD próprio

| Origem | Tela | Gestão de registros |
|---|---|---|
| kMeet (Infomaniak) | [P-01 · Entrada do kMeet](../protótipo/videoconferencia/index.html#/inventario/kmeet/P-01) | Atalho para [Reuniões](../protótipo/videoconferencia/index.html#/reunioes) |
| kMeet (Infomaniak) | [P-02 · Definições do portal](../protótipo/videoconferencia/index.html#/inventario/kmeet/P-02) | Prévia do inventário |
| kMeet (Infomaniak) | [P-03 · Formulário da reunião](../protótipo/videoconferencia/index.html#/inventario/kmeet/P-03) | Atalho para [Reuniões](../protótipo/videoconferencia/index.html#/reunioes) |
| kMeet (Infomaniak) | [P-04 · Definições · Vídeo](../protótipo/videoconferencia/index.html#/inventario/kmeet/P-04) | Prévia do inventário |
| kMeet (Infomaniak) | [P-05 · Criar reunião · Proteção](../protótipo/videoconferencia/index.html#/inventario/kmeet/P-05) | Atalho para [Reuniões](../protótipo/videoconferencia/index.html#/reunioes) |
| kMeet (Infomaniak) | [P-06 · Participar por código](../protótipo/videoconferencia/index.html#/inventario/kmeet/P-06) | Prévia do inventário |
| kMeet (Infomaniak) | [S-01 · Pré-entrada da reunião](../protótipo/videoconferencia/index.html#/inventario/kmeet/S-01) | Prévia do inventário |
| kMeet (Infomaniak) | [S-02 · Pré-entrada](../protótipo/videoconferencia/index.html#/inventario/kmeet/S-02) | Prévia do inventário |
| kMeet (Infomaniak) | [S-03 · Abrir definições](../protótipo/videoconferencia/index.html#/inventario/kmeet/S-03) | Prévia do inventário |
| kMeet (Infomaniak) | [S-04 · Pré-entrada com dispositivos de teste](../protótipo/videoconferencia/index.html#/inventario/kmeet/S-04) | Prévia do inventário |
| kMeet (Infomaniak) | [S-05 · Sala · Abrir definições](../protótipo/videoconferencia/index.html#/inventario/kmeet/S-05) | Prévia do inventário |
| kMeet (Infomaniak) | [S-06 · Pré-entrada do link criado](../protótipo/videoconferencia/index.html#/inventario/kmeet/S-06) | Prévia do inventário |
| kMeet (Infomaniak) | [S-07 · Sala · Barra de reunião](../protótipo/videoconferencia/index.html#/inventario/kmeet/S-07) | Prévia do inventário |
| kMeet (Infomaniak) | [S-08 · Sala · Chat](../protótipo/videoconferencia/index.html#/inventario/kmeet/S-08) | Prévia do inventário |
| MiroTalk SFU | [P-01 · Entrada por sala temporária](../protótipo/videoconferencia/index.html#/inventario/mirotalk-sfu/P-01) | Prévia do inventário |
| MiroTalk SFU | [S-01 · Sala temporária com áudio e vídeo desligados](../protótipo/videoconferencia/index.html#/inventario/mirotalk-sfu/S-01) | Prévia do inventário |
| MiroTalk SFU | [S-02 · Chat](../protótipo/videoconferencia/index.html#/inventario/mirotalk-sfu/S-02) | Prévia do inventário |
| MiroTalk SFU | [S-03 · Participants](../protótipo/videoconferencia/index.html#/inventario/mirotalk-sfu/S-03) | Prévia do inventário |
| MiroTalk SFU | [S-04 · Toggle the settings](../protótipo/videoconferencia/index.html#/inventario/mirotalk-sfu/S-04) | Prévia do inventário |
| plugNmeet | [P-01 · Demonstração · formulário](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/P-01) | Prévia do inventário |
| plugNmeet | [P-02 · Identificação de sala personalizada](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/P-02) | Prévia do inventário |
| plugNmeet | [S-01 · Pré-entrada da demonstração](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/S-01) | Prévia do inventário |
| plugNmeet | [S-02 · Sala demonstrativa · Participação sem microfone](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/S-02) | Prévia do inventário |
| plugNmeet | [S-03 · Show Chat](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/S-03) | Prévia do inventário |
| plugNmeet | [S-04 · Reactions](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/S-04) | Prévia do inventário |
| plugNmeet | [S-05 · Show Whiteboard](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/S-05) | Prévia do inventário |
| plugNmeet | [S-06 · More options](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/S-06) | Prévia do inventário |
| plugNmeet | [S-07 · Configurações de bloqueio](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/S-07) | Prévia do inventário |
| plugNmeet | [S-08 · Manage Waiting Room](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/S-08) | Prévia do inventário |
| plugNmeet | [S-09 · Manage Breakout Rooms](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/S-09) | Prévia do inventário |
| plugNmeet | [S-10 · Play External Video](../protótipo/videoconferencia/index.html#/inventario/plugnmeet/S-10) | Prévia do inventário |
