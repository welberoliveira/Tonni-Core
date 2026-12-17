# Referências sem rota candidata

Revisão de 14 de dezembro de 2026 · [Matriz de origem](../../../docs/rastreabilidade/expansao-inventario.md) · [Resultado da homologação](homologacao-conjunta.md)

Cada link abre a ficha levantada no sistema de origem. As 80 referências aparecem uma vez, agrupadas pela principal verificação proposta. Um mesmo fluxo pode incluir várias telas. As classificações orientam a análise e não retiram referências da matriz.

| Módulo | Fluxo ou acesso | Dados externos ou equipamentos | Aplicabilidade | Ajuda e documentação | Total |
|---|---:|---:|---:|---:|---:|
| Logística | 0 | 13 | 4 | 0 | 17 |
| Advocacia | 0 | 8 | 14 | 1 | 23 |
| Contabilidade | 0 | 10 | 6 | 0 | 16 |
| Recarga de veículos | 0 | 0 | 0 | 0 | 0 |
| Busca de editais | 0 | 3 | 1 | 0 | 4 |
| Videoconferência | 0 | 0 | 1 | 0 | 1 |
| Óticas | 0 | 1 | 18 | 0 | 19 |
| **Total** | 0 | 35 | 44 | 1 | 80 |

## Como tratar as pendências

1. Começar pelos fluxos com efeito em estoque, cobrança ou acesso de terceiros. Conferir os campos, a autorização, o resultado persistido e o cancelamento antes de vincular uma rota.
2. Nas integrações, registrar a origem dos dados e o comportamento diante de indisponibilidade. Usar serviços de homologação e dispositivos de teste.
3. Decidir a aplicabilidade de demonstrações, preços, versões e recursos específicos de fornecedores. Manter a justificativa no inventário.
4. Separar a explicação de procedimentos locais da análise de documentos ou dúvidas jurídicas por serviços de IA.

## Logística

| Revisão | Origem e referências | Próxima verificação |
|---|---|---|
| Dados externos ou equipamentos | **DotCompany Transportadora** · [S-04 Dashboard](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-04-dashboard>) · [S-07 Inutilizar Numeracao](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-07-inutilizar-numeracao>) · [S-13 Dashboard](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-13-dashboard>) · [S-16 Parâmetros](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-16-parametros>) · [S-99 Detalhe de cte](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-99-detalhe-de-cte>) · [S-103 Detalhe de cte](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-103-detalhe-de-cte>) | Validar CT-e, MDF-e, parâmetros fiscais, consulta de situação e inutilização em ambiente de homologação fiscal. |
| Dados externos ou equipamentos | **DotCompany Transportadora** · [S-21 App do Motorista](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-21-app-do-motorista>) · [S-22 Rastreio ao vivo](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-22-rastreio-ao-vivo>) · [S-25 Escanear etiqueta](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-25-escanear-etiqueta>) · [S-29 Rastreio por NF](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-29-rastreio-por-nf>) · [S-55 Rastreador GPS](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-55-rastreador-gps>) | Delimitar a operação do motorista no celular, leitura de etiqueta, rastreamento ao vivo e consulta por nota. Validar aparelhos, sinal e permissões. |
| Dados externos ou equipamentos | **WMS Pro** · [S-52 Recebimento · Buscar por Chave](<../../../Sistemas/Analises/logistica/wms-pro/analise.md#s-52-recebimento-buscar-por-chave>) · [S-53 Recebimento · Importações NF-e](<../../../Sistemas/Analises/logistica/wms-pro/analise.md#s-53-recebimento-importacoes-nf-e>) | Verificar consulta por chave, importação de itens e duplicidade de NF-e antes do recebimento. |
| Aplicabilidade | **DotCompany Transportadora** · [P-01 Acesso à demonstração](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#p-01-acesso-a-demonstracao>) · [P-02 Aviso de entrada](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#p-02-aviso-de-entrada>) | Separar a apresentação e os avisos da demonstração do acesso da equipe. |
| Aplicabilidade | **DotCompany Transportadora** · [S-54 Ligar/Desligar Recursos](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-54-ligar-desligar-recursos>) | Definir os recursos configuráveis por empresa e os que dependem da licença. |
| Aplicabilidade | **WMS Pro** · [S-23 Assinatura](<../../../Sistemas/Analises/logistica/wms-pro/analise.md#s-23-assinatura>) | Decidir se o plano contratado aparece no módulo ou na administração central. |

## Advocacia

| Revisão | Origem e referências | Próxima verificação |
|---|---|---|
| Dados externos ou equipamentos | **ADVOCACIA (Fragasoft)** · [S-14 Mapas e Rotas](<../../../Sistemas/Analises/advocacia/fragasoft/analise.md#s-14-mapas-e-rotas>) · [S-15 Otimização de Rotas](<../../../Sistemas/Analises/advocacia/fragasoft/analise.md#s-15-otimizacao-de-rotas>) | Confirmar o provedor de mapas e os critérios de otimização de trajetos. |
| Dados externos ou equipamentos | **ADVOCACIA (Fragasoft)** · [S-21 Notas Fiscais](<../../../Sistemas/Analises/advocacia/fragasoft/analise.md#s-21-notas-fiscais>) · [S-43 Notas Fiscais · + Novo](<../../../Sistemas/Analises/advocacia/fragasoft/analise.md#s-43-notas-fiscais-novo>) · [S-60 Notas Fiscais · Config. Fiscal](<../../../Sistemas/Analises/advocacia/fragasoft/analise.md#s-60-notas-fiscais-config-fiscal>) | Verificar configuração fiscal e criação e consulta de notas no ambiente de homologação do emissor. |
| Dados externos ou equipamentos | **ADVOCACIA (Fragasoft)** · [S-63 Configurações · ✉️ E-mail próprio](<../../../Sistemas/Analises/advocacia/fragasoft/analise.md#s-63-configuracoes-e-mail-proprio>) | Verificar a configuração de e-mail do escritório com servidor local de teste. |
| Dados externos ou equipamentos | **Painel Adv** · [S-12 Pesquisar Terceiros](<../../../Sistemas/Analises/advocacia/painel-adv/analise.md#s-12-pesquisar-terceiros>) · [S-23 Pesquisar Terceiros · Veículos](<../../../Sistemas/Analises/advocacia/painel-adv/analise.md#s-23-pesquisar-terceiros-veiculos>) | Confirmar fonte autorizada e permissões para consultas de terceiros e veículos. |
| Aplicabilidade | **ADVOCACIA (Fragasoft)** · [S-27 Minha assinatura](<../../../Sistemas/Analises/advocacia/fragasoft/analise.md#s-27-minha-assinatura>) | Decidir onde consultar a assinatura do escritório. |
| Aplicabilidade | **Judite** · [P-01 Acesso público à demonstração](<../../../Sistemas/Analises/advocacia/judite/analise.md#p-01-acesso-publico-a-demonstracao>) | Delimitar a entrada pública do ambiente de demonstração. |
| Aplicabilidade | **Judite** · [S-13 Agentes](<../../../Sistemas/Analises/advocacia/judite/analise.md#s-13-agentes>) · [S-14 Workflows](<../../../Sistemas/Analises/advocacia/judite/analise.md#s-14-workflows>) · [S-15 Rotinas](<../../../Sistemas/Analises/advocacia/judite/analise.md#s-15-rotinas>) · [S-16 Datasets](<../../../Sistemas/Analises/advocacia/judite/analise.md#s-16-datasets>) · [S-17 Apps](<../../../Sistemas/Analises/advocacia/judite/analise.md#s-17-apps>) · [S-18 Bases de conhecimento](<../../../Sistemas/Analises/advocacia/judite/analise.md#s-18-bases-de-conhecimento>) · [S-19 Tabelas](<../../../Sistemas/Analises/advocacia/judite/analise.md#s-19-tabelas>) · [S-20 Skills](<../../../Sistemas/Analises/advocacia/judite/analise.md#s-20-skills>) · [S-21 Contexto](<../../../Sistemas/Analises/advocacia/judite/analise.md#s-21-contexto>) · [S-30 a revisão humana em ação](<../../../Sistemas/Analises/advocacia/judite/analise.md#s-30-a-revisao-humana-em-acao>) · [S-31 Execuções](<../../../Sistemas/Analises/advocacia/judite/analise.md#s-31-execucoes>) | Definir o escopo dos agentes, das bases de conhecimento e das rotinas automatizadas, incluindo aprovação humana e histórico. |
| Aplicabilidade | **Painel Adv** · [P-01 Entrada da demonstração](<../../../Sistemas/Analises/advocacia/painel-adv/analise.md#p-01-entrada-da-demonstracao>) | Definir se o acesso à demonstração integra o produto. |
| Ajuda e documentação | **Painel Adv** · [S-13 Dúvidas](<../../../Sistemas/Analises/advocacia/painel-adv/analise.md#s-13-duvidas>) | A origem usa um assistente de IA com contexto de cliente e processo, transcrição e análise de anexos. Definir provedor, política de sigilo e revisão das respostas antes de habilitar o envio. |

## Contabilidade

| Revisão | Origem e referências | Próxima verificação |
|---|---|---|
| Dados externos ou equipamentos | **DotCompany Contador** · [S-12 Saúde Fiscal](<../../../Sistemas/Analises/contabilidade/dotcompany-contador/analise.md#s-12-saude-fiscal>) · [S-13 NFS-e Rápida](<../../../Sistemas/Analises/contabilidade/dotcompany-contador/analise.md#s-13-nfs-e-rapida>) · [S-14 Pendências para emitir nota](<../../../Sistemas/Analises/contabilidade/dotcompany-contador/analise.md#s-14-pendencias-para-emitir-nota>) · [S-43 100 NF-e](<../../../Sistemas/Analises/contabilidade/dotcompany-contador/analise.md#s-43-100-nf-e>) · [S-45 100 NF-e](<../../../Sistemas/Analises/contabilidade/dotcompany-contador/analise.md#s-45-100-nf-e>) · [S-49 100 NF-e](<../../../Sistemas/Analises/contabilidade/dotcompany-contador/analise.md#s-49-100-nf-e>) · [S-51 99 NF-e](<../../../Sistemas/Analises/contabilidade/dotcompany-contador/analise.md#s-51-99-nf-e>) · [S-53 100 NF-e](<../../../Sistemas/Analises/contabilidade/dotcompany-contador/analise.md#s-53-100-nf-e>) | Identificar a fonte dos diagnósticos fiscais e das telas de NF-e. Validar as pendências e a emissão de NFS-e em ambiente próprio. |
| Dados externos ou equipamentos | **Orizon Gestão** · [S-08 Fiscal](<../../../Sistemas/Analises/contabilidade/orizon-gestao/analise.md#s-08-fiscal>) · [S-17 Assistente de emissão](<../../../Sistemas/Analises/contabilidade/orizon-gestao/analise.md#s-17-assistente-de-emissao>) | Verificar pré-requisitos fiscais do assistente de emissão com serviço de testes. |
| Aplicabilidade | **DotCompany Contador** · [P-01 Entrada da solução Contabilidade](<../../../Sistemas/Analises/contabilidade/dotcompany-contador/analise.md#p-01-entrada-da-solucao-contabilidade>) · [S-16 Previsão da minha fatura](<../../../Sistemas/Analises/contabilidade/dotcompany-contador/analise.md#s-16-previsao-da-minha-fatura>) | Separar o acesso ao aplicativo da cobrança do serviço contratado. |
| Aplicabilidade | **FullContab** · [P-01 Cadastro de escritório](<../../../Sistemas/Analises/contabilidade/fullcontab/analise.md#p-01-cadastro-de-escritorio>) | Comparar a abertura do escritório com a configuração da empresa no Core. |
| Aplicabilidade | **Orizon Gestão** · [P-02 Seleção da demonstração](<../../../Sistemas/Analises/contabilidade/orizon-gestao/analise.md#p-02-selecao-da-demonstracao>) · [P-03 Entrada do portal contábil](<../../../Sistemas/Analises/contabilidade/orizon-gestao/analise.md#p-03-entrada-do-portal-contabil>) · [S-15 Administração · Plano e assinatura](<../../../Sistemas/Analises/contabilidade/orizon-gestao/analise.md#s-15-administracao-plano-e-assinatura>) | Separar seleção de demonstração, portal do escritório e gestão de assinatura. |

## Recarga de veículos

As 50 referências têm rotas candidatas. A matriz registra as diferenças de escopo, incluindo serviços de pagamento, instalação de versões do aplicativo, comandos remotos e compatibilidade física com estações.

## Busca de editais

| Revisão | Origem e referências | Próxima verificação |
|---|---|---|
| Dados externos ou equipamentos | **Compras.gov.br** · [S-07 Ata da sessão · Identificador](<../../../Sistemas/Analises/busca-de-editais/compras-gov-br/analise.md#s-07-ata-da-sessao-identificador>) | Confirmar onde consultar a ata com as cinco partes do identificador e testar um caso existente e um ausente. |
| Dados externos ou equipamentos | **Portal de Compras Públicas** · [S-04 Processos exclusivos para ME](<../../../Sistemas/Analises/busca-de-editais/portal-de-compras-publicas/analise.md#s-04-processos-exclusivos-para-me>) · [S-05 Filtro de baixa concorrência](<../../../Sistemas/Analises/busca-de-editais/portal-de-compras-publicas/analise.md#s-05-filtro-de-baixa-concorrencia>) | Identificar a fonte de exclusividade e a regra de baixa concorrência. Quando o dado faltar, diferenciar desconhecido de negativo. |
| Aplicabilidade | **Portal Nacional de Contratações Públicas (PNCP)** · [P-01 Apresentação do PNCP](<../../../Sistemas/Analises/busca-de-editais/pncp/analise.md#p-01-apresentacao-do-pncp>) | Definir se a apresentação pública do PNCP tem função no aplicativo. |

## Videoconferência

| Revisão | Origem e referências | Próxima verificação |
|---|---|---|
| Aplicabilidade | **plugNmeet** · [P-01 Demonstração · formulário](<../../../Sistemas/Analises/comunicacao-corporativa-por-videochamada/plugnmeet/analise.md#p-01-demonstracao-formulario>) | Formulário da demonstração do fornecedor. O Core configura o serviço de mídia no servidor. Manter chaves e segredos fora da tela de reunião. |

## Óticas

| Revisão | Origem e referências | Próxima verificação |
|---|---|---|
| Dados externos ou equipamentos | **ÓTICAS (Fragasoft)** · [D-04 Pix, e-mail e menu](<../../../Sistemas/Analises/oticas/fragasoft/analise.md#d-04>) | Identificar requisitos de Pix, e-mail e menu. Testar somente com dados fictícios e provedores autorizados. |
| Aplicabilidade | **Be-Focus** · [P-01 Apresentação e preços](<../../../Sistemas/Analises/oticas/be-focus/analise.md#p-01>) | Verificar a aplicabilidade da página de preços. |
| Aplicabilidade | **Brnamgy Optical Stores** · [P-01 Apresentação do módulo Optical stores](<../../../Sistemas/Analises/oticas/brnamgy/analise.md#p-01>) · [P-02 Entrada automática da demonstração](<../../../Sistemas/Analises/oticas/brnamgy/analise.md#p-02>) | Separar demonstração automática e apresentação comercial do acesso de produção. |
| Aplicabilidade | **ÓTICAS (Fragasoft)** · [P-02 Entrada da demonstração](<../../../Sistemas/Analises/oticas/fragasoft/analise.md#p-02>) | Definir se a entrada da demonstração deve ter uma tela equivalente. |
| Aplicabilidade | **LinceIA** · [P-01 Teste o LinceIA grátis](<../../../Sistemas/Analises/oticas/linceia/analise.md#p-01>) · [P-05 Preço do LinceIA](<../../../Sistemas/Analises/oticas/linceia/analise.md#p-05>) · [P-06 Apresentação e exemplos](<../../../Sistemas/Analises/oticas/linceia/analise.md#p-06>) · [P-07 E-mail confirmado](<../../../Sistemas/Analises/oticas/linceia/analise.md#p-07>) | Distinguir apresentação, preços e ativação da conta de demonstração. |
| Aplicabilidade | **Oculara** · [P-01 Cadastre sua ótica](<../../../Sistemas/Analises/oticas/oculara/analise.md#p-01>) · [P-06 Apresentação e exemplos](<../../../Sistemas/Analises/oticas/oculara/analise.md#p-06>) · [P-07 Confirme seu e-mail](<../../../Sistemas/Analises/oticas/oculara/analise.md#p-07>) | Delimitar a criação pública da ótica, exemplos e confirmação de e-mail. |
| Aplicabilidade | **OpticHub** · [P-01 Apresentação comercial](<../../../Sistemas/Analises/oticas/optichub/analise.md#p-01>) · [P-02 Recursos](<../../../Sistemas/Analises/oticas/optichub/analise.md#p-02>) · [P-04 Criar Conta](<../../../Sistemas/Analises/oticas/optichub/analise.md#p-04>) · [P-06 Esqueceu a senha? · 404](<../../../Sistemas/Analises/oticas/optichub/analise.md#p-06>) | Separar divulgação e criação de conta. A origem registrou erro 404 na recuperação de senha. Conferir o fluxo do Core de forma independente. |
| Aplicabilidade | **Vizum** · [P-01 Criar conta no Visum](<../../../Sistemas/Analises/oticas/vizum/analise.md#p-01>) · [P-06 Apresentação e exemplos](<../../../Sistemas/Analises/oticas/vizum/analise.md#p-06>) · [P-07 Verifique seu Email](<../../../Sistemas/Analises/oticas/vizum/analise.md#p-07>) | Revisar a necessidade de cadastro público, exemplos e verificação de e-mail. |
