# Referências sem rota candidata

Revisão de 15 de dezembro de 2026 · [Matriz de origem](../../../docs/rastreabilidade/expansao-inventario.md) · [Resultado da homologação](homologacao-conjunta.md)

As 1.286 referências dos sete módulos têm uma rota candidata. A matriz registra 542 observações de escopo. O quadro contabiliza as referências que carecem de rota. As seções abaixo explicam os limites da validação local e os testes adicionais para homologar integrações.

| Módulo | Fluxo ou acesso | Dados externos ou equipamentos | Aplicabilidade | Ajuda e documentação | Total |
|---|---:|---:|---:|---:|---:|
| Logística | 0 | 0 | 0 | 0 | 0 |
| Advocacia | 0 | 0 | 0 | 0 | 0 |
| Contabilidade | 0 | 0 | 0 | 0 | 0 |
| Recarga de veículos | 0 | 0 | 0 | 0 | 0 |
| Busca de editais | 0 | 0 | 0 | 0 | 0 |
| Videoconferência | 0 | 0 | 0 | 0 | 0 |
| Óticas | 0 | 0 | 0 | 0 | 0 |
| **Total** | 0 | 0 | 0 | 0 | 0 |

## Como revisar os vínculos

1. Começar pelos fluxos com efeito em estoque, cobrança ou acesso de terceiros. Conferir os campos, a autorização, o resultado persistido e o cancelamento antes de concluir a homologação de cada fluxo.
2. Nas integrações, registrar a origem dos dados e o comportamento diante de indisponibilidade. Usar serviços de homologação e dispositivos de teste.
3. Separar o cálculo e a consulta locais de operações que exigem autorização de um emissor fiscal. Conferir as diferenças de escopo também nas telas já vinculadas.
4. Separar a explicação de procedimentos locais da análise de documentos ou dúvidas jurídicas por serviços de IA.

## Logística

As 246 referências têm rotas candidatas. As novas páginas de CT-e e MDF-e cobrem a conferência local e o registro de retornos informados. Confira as [limitações e evidências](homologacao-conjunta.md#documentos-de-transporte) antes de planejar a homologação externa. O Core não envia solicitações de autorização, inutilização, encerramento ou cancelamento fiscal para esses documentos.

## Advocacia

As 123 referências têm rotas candidatas. Os três vínculos mais recentes correspondem às fichas do Painel Adv. Consulte as [evidências no Chrome](homologacao-conjunta.md#consultas-de-advocacia) e a [configuração local](../../../docs/rastreabilidade/consultas-advocacia.md).

| Referência | Rota | O que ainda precisa de verificação |
|---|---|---|
| S-12 · Pesquisar terceiros | `/advocacia/pesquisas/terceiros` | Comparar a pesquisa interna por nome, CPF ou CNPJ e OAB com uma fonte autorizada. Verificar a cobertura, os homônimos, as credenciais e os retornos do provedor por filial. |
| S-23 · Veículos | `/advocacia/pesquisas/veiculos` | Homologar a fonte de veículos com dados permitidos para a finalidade da consulta. A base interna guarda retornos conferidos e o ensaio externo usou um simulador local. |
| S-13 · Dúvidas | `/advocacia/escritorio/duvidas` | Avaliar a qualidade das respostas e da transcrição com os responsáveis pelo escritório. O reconhecimento de texto em imagens não analisa o conteúdo visual em geral. A revisão humana continua necessária. |

O cadastro e a consulta de notas, a configuração do emitente e os rascunhos para envio ao contador estão disponíveis. Continuam fora do aceite a transmissão fiscal, a instalação de certificados e o envio automático de mensagens.

## Contabilidade

As 140 referências têm rotas candidatas. A caixa fiscal, a emissão rápida e o assistente usam os dados da carteira. O registro de um retorno informado pelo escritório não substitui o protocolo do órgão emissor. A autorização externa, a validação contra os esquemas oficiais do ambiente de destino e a configuração das credenciais precisam de homologação própria.

## Recarga de veículos

As 50 referências têm rotas candidatas. A matriz registra as diferenças de escopo, incluindo serviços de pagamento, instalação de versões do aplicativo, comandos remotos e compatibilidade física com estações.

## Busca de editais

As 28 referências têm rotas candidatas. A consulta por identificador de sessão foi verificada contra a ata retornada pelo SIASGnet. As classificações de exclusividade e baixa concorrência vêm do Portal de Compras Públicas. Consulte os [testes e limites das integrações](homologacao-conjunta.md#consultas-de-editais).

## Videoconferência

As 31 referências têm rotas candidatas. A prévia aberta permite simular o ingresso. Apenas a área autenticada realiza chamadas. As credenciais do provedor continuam no servidor.

## Óticas

As 668 referências têm rotas candidatas. O tour bilíngue e as telas de planos e avaliação atendem à jornada de apresentação. A existência da rota não comprova equivalência integral de campos, regras comerciais ou integrações de cada fornecedor.
