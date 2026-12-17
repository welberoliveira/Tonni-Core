# Referências sem rota candidata

Revisão de 15 de dezembro de 2026 · [Matriz de origem](../../../docs/rastreabilidade/expansao-inventario.md) · [Resultado da homologação](homologacao-conjunta.md)

Cada link abre a ficha levantada no sistema de origem. As 12 referências aparecem uma vez, agrupadas pela principal verificação proposta. Um mesmo fluxo pode incluir várias telas. As classificações orientam a análise e não retiram referências da matriz.

| Módulo | Fluxo ou acesso | Dados externos ou equipamentos | Aplicabilidade | Ajuda e documentação | Total |
|---|---:|---:|---:|---:|---:|
| Logística | 0 | 6 | 0 | 0 | 6 |
| Advocacia | 0 | 2 | 0 | 1 | 3 |
| Contabilidade | 0 | 0 | 0 | 0 | 0 |
| Recarga de veículos | 0 | 0 | 0 | 0 | 0 |
| Busca de editais | 0 | 3 | 0 | 0 | 3 |
| Videoconferência | 0 | 0 | 0 | 0 | 0 |
| Óticas | 0 | 0 | 0 | 0 | 0 |
| **Total** | 0 | 11 | 0 | 1 | 12 |

## Como tratar as pendências

1. Começar pelos fluxos com efeito em estoque, cobrança ou acesso de terceiros. Conferir os campos, a autorização, o resultado persistido e o cancelamento antes de vincular uma rota.
2. Nas integrações, registrar a origem dos dados e o comportamento diante de indisponibilidade. Usar serviços de homologação e dispositivos de teste.
3. Separar o cálculo e a consulta locais de operações que exigem autorização de um emissor fiscal. Conferir as diferenças de escopo também nas telas já vinculadas.
4. Separar a explicação de procedimentos locais da análise de documentos ou dúvidas jurídicas por serviços de IA.

## Logística

| Revisão | Origem e referências | Próxima verificação |
|---|---|---|
| Dados externos ou equipamentos | **DotCompany Transportadora** · [S-04 Dashboard](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-04-dashboard>) · [S-07 Inutilizar Numeracao](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-07-inutilizar-numeracao>) · [S-13 Dashboard](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-13-dashboard>) · [S-16 Parâmetros](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-16-parametros>) · [S-99 Detalhe de cte](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-99-detalhe-de-cte>) · [S-103 Detalhe de cte](<../../../Sistemas/Analises/logistica/dotcompany-transportadora/analise.md#s-103-detalhe-de-cte>) | Validar CT-e, MDF-e, parâmetros fiscais, consulta de situação e inutilização em ambiente de homologação fiscal. |

## Advocacia

| Revisão | Origem e referências | Próxima verificação |
|---|---|---|
| Dados externos ou equipamentos | **Painel Adv** · [S-12 Pesquisar Terceiros](<../../../Sistemas/Analises/advocacia/painel-adv/analise.md#s-12-pesquisar-terceiros>) · [S-23 Pesquisar Terceiros · Veículos](<../../../Sistemas/Analises/advocacia/painel-adv/analise.md#s-23-pesquisar-terceiros-veiculos>) | Confirmar fonte autorizada e permissões para consultas de terceiros e veículos. |
| Ajuda e documentação | **Painel Adv** · [S-13 Dúvidas](<../../../Sistemas/Analises/advocacia/painel-adv/analise.md#s-13-duvidas>) | A origem usa um assistente de IA com contexto de cliente e processo, transcrição e análise de anexos. Definir provedor, política de sigilo e revisão das respostas antes de habilitar o envio. |

O cadastro e a consulta de notas, a configuração do emitente e os rascunhos para envio ao contador estão disponíveis. Continuam fora do aceite a transmissão fiscal, a instalação de certificados e o envio automático de mensagens.

## Contabilidade

As 140 referências têm rotas candidatas. A caixa fiscal, a emissão rápida e o assistente usam os dados da carteira. O registro de um retorno informado pelo escritório não substitui o protocolo do órgão emissor. A autorização externa, a validação contra os esquemas oficiais do ambiente de destino e a configuração das credenciais precisam de homologação própria.

## Recarga de veículos

As 50 referências têm rotas candidatas. A matriz registra as diferenças de escopo, incluindo serviços de pagamento, instalação de versões do aplicativo, comandos remotos e compatibilidade física com estações.

## Busca de editais

| Revisão | Origem e referências | Próxima verificação |
|---|---|---|
| Dados externos ou equipamentos | **Compras.gov.br** · [S-07 Ata da sessão · Identificador](<../../../Sistemas/Analises/busca-de-editais/compras-gov-br/analise.md#s-07-ata-da-sessao-identificador>) | O [SIASGnet](https://www2.comprasnet.gov.br/siasgnet-sp/consultarAta.do) apresenta cinco campos de identificação. A busca por atas de registro de preços do PNCP não valida a ata da sessão. Conferir com um identificador publicado de cinco partes e outro ausente, além da ação de limpar e do tratamento de indisponibilidade. |
| Dados externos ou equipamentos | **Portal de Compras Públicas** · [S-04 Processos exclusivos para ME](<../../../Sistemas/Analises/busca-de-editais/portal-de-compras-publicas/analise.md#s-04-processos-exclusivos-para-me>) · [S-05 Filtro de baixa concorrência](<../../../Sistemas/Analises/busca-de-editais/portal-de-compras-publicas/analise.md#s-05-filtro-de-baixa-concorrencia>) | A [pesquisa do portal](https://www.portaldecompraspublicas.com.br/processos) exibe os dois filtros. O [manual do Compras.gov.br, p. 100](https://www.gov.br/compras/pt-br/acesso-a-informacao/manuais/manual-dados-abertos/manual-api-compras.pdf#page=100) descreve `tipoBeneficio` e `tipoBeneficioNome` por item. Conferir um processo exclusivo, outro misto e outro sem dados. Para baixa concorrência, confirmar a classificação da fonte e confrontar um exemplo incluído e um excluído. Não inferir o resultado de todo o processo a partir de um item ou da ausência de informação. |

## Videoconferência

As 31 referências têm rotas candidatas. A prévia aberta permite simular o ingresso. Apenas a área autenticada realiza chamadas. As credenciais do provedor continuam no servidor.

## Óticas

As 668 referências têm rotas candidatas. O tour bilíngue e as telas de planos e avaliação atendem à jornada de apresentação. A existência da rota não comprova equivalência integral de campos, regras comerciais ou integrações de cada fornecedor.
