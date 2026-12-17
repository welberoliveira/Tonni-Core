# Homologação conjunta local dos sete módulos

**14 de dezembro de 2026 · Cenários técnicos locais aprovados.** A configuração de homologação ativou os sete módulos juntos. A reversão manteve os oito originais disponíveis. A publicação em produção continua pendente de aceite funcional e de validação das integrações no ambiente de destino.

## Agenda, atendimento e financeiro de Advocacia

A rodada acrescentou dez rotinas ao módulo. O Chrome verificou o fluxo na filial de demonstração com dados fictícios. Para conferir os valores abaixo nas capturas, procure a referência `9d973f39`. O extrato traz também duas execuções anteriores com outros identificadores. Cada execução deixou R$ 200,00 no caixa fictício.

| Cenário | Resultado observado |
|---|---|
| Publicação e audiência | A criação do compromisso vinculou a publicação ao processo. A edição da sala de 4 para 8 preservou a referência à publicação. |
| Agenda a 390 px | Os filtros de processo, responsável, categoria, tipo, cliente e texto localizaram uma única audiência no dia 17/12. A conclusão da audiência e do atendimento reduziu a lista de cinco pendências às três parcelas abertas. |
| Parcelas | O contrato de R$ 1.000,00 gerou três títulos. A primeira parcela foi de R$ 333,34. O recebimento de R$ 200,00 deixou R$ 800,00 em aberto, sem duplicar o contrato na agenda. |
| Repasse e proteção do saldo | O sistema recusou um repasse de R$ 201,00. Após pagar R$ 75,00 ao fornecedor, a posição do responsável ficou em R$ 125,00. O sistema bloqueou o estorno da entrada comprometida. |
| Estorno | A reversão da saída reabriu o título. Após o cancelamento do compromisso, o valor comprometido voltou a zero. O extrato conservou a contrapartida e a posição do responsável voltou a R$ 200,00. |
| Custo da hora | O cenário de oito horas resultou em R$ 634,96. A edição para dez horas recalculou R$ 793,70. A exclusão arquivou a simulação. |

[Calendário](calendario-juridico.png) · [Agenda no celular](agenda-celular.png) · [Honorários e repasse](honorarios-repasse.png) · [Posição mensal](financeiro-mensal.png) · [Extrato](extrato-escritorio.png) · [Custo da hora](custo-hora.png)

Os testes de aplicação também cobriram a separação por filial e permissões, os vencimentos em 31 de janeiro, 29 de fevereiro e 31 de março de 2028 e o estorno em mês posterior ao recebimento. Os prazos dependem de conferência manual. Importação pelo DJEN, avisos externos, emissão fiscal e liquidação bancária permanecem pendentes.

## Ondas de separação no Chrome

| Cenário | Resultado observado |
|---|---|
| Seleção e edição | A busca e a edição preservaram dois pedidos. A liberação reservou quatro unidades no mesmo endereço. |
| Divergência | Uma contagem de uma unidade para um pedido de duas impediu a conclusão. Após a recontagem, o histórico manteve a diferença e a justificativa. |
| Cancelamento a 390 px | O terceiro pedido voltou à fila. O cancelamento liberou suas duas unidades e manteve as quatro dos dois pedidos anteriores. |
| Volume e saldo | As três páginas mostraram 25, 25 e 1 pedidos distintos. A seleção ficou limitada a 50. A liberação sem saldo suficiente preservou as reservas existentes. |
| Conferência cega com duas contas | A leitura de duas unidades para um pedido de três bloqueou a conclusão. A segunda leitura de três permitiu a conferência. Ao cancelar a onda, a reserva do pedido avulso permaneceu em cinco unidades. |

[Seleção de pedidos](onda-selecao.png) · [Onda concluída](onda-concluida.png) · [Onda com recontagem independente](onda-conferencia-cega.png)

## Recebimento, saída e devolução

A entrada direta continua disponível. Na conferência cega, o administrador informa até 50 linhas com um palete opcional por linha. A primeira contagem trouxe 14 das 17 unidades do primeiro lote e quatro das quatro do segundo. O estoque permaneceu inalterado até a aprovação. O operador recebeu a recontagem em branco, sem acesso à previsão, ao custo ou aos resultados anteriores. A aprovação registrou dois lotes, um com palete e localização e outro aguardando alocação.

[Contagem no celular](contagem-operador.png) · [Divergência de três unidades](conferencia-divergencia.png) · [Aprovação e lotes](conferencia-recebida.png)

A conferência de saída é opcional. O teste atribuiu ao técnico a permissão de conferência, sem Operações e Relatórios, e restaurou as permissões anteriores ao terminar. A leitura de um lote errado bloqueou o romaneio. A correção e a nova leitura ficaram no histórico. O resumo do pedido individual passou a mostrar as cinco unidades conferidas e a data no formato brasileiro.

A varredura confirmou um único campo de quantidade em Devoluções. A entrega reduziu o saldo de 17 para 12 unidades. O retorno de duas elevou o saldo físico e o disponível a **14 unidades**, sem reserva. Um teste adicional no MySQL recusou uma devolução que excederia a quantidade entregue.

[Conferência no celular](saida-operador.png) · [Pedido corrigido](saida-conferida.png) · [Devolução parcial](devolucao-parcial.png)

## Regressão dos sete módulos

A solução compilou sem erros ou avisos. Os **483 testes .NET** passaram sem falhas ou casos ignorados. A contagem inclui oito testes específicos de Advocacia, oito de Logística e três de Videoconferência. A varredura HTTP verificou as rotas, a presença e a unicidade dos campos nos formulários de criação e nos modelos de grade. A seleção dinâmica de pedidos foi verificada no componente de ondas e no navegador.

| Módulo | Rotinas | Formulários | Controles | Cadastro usado para criar, consultar, editar e excluir |
|---|---:|---:|---:|---|
| [Logística](../../../docs/rastreabilidade/expansao-inventario.md#logistica) | 22 | 17 | 104 | Depositantes |
| [Advocacia](../../../docs/rastreabilidade/expansao-inventario.md#advocacia) | 21 | 17 | 127 | Clientes |
| [Contabilidade](../../../docs/rastreabilidade/expansao-inventario.md#contabilidade) | 17 | 13 | 69 | Empresas |
| [Recarga](../../../docs/rastreabilidade/expansao-inventario.md#recarga) | 13 | 9 | 38 | Estações |
| [Editais](../../../docs/rastreabilidade/expansao-inventario.md#editais) | 5 | 1 | 4 | Alertas |
| [Videoconferência](../../../docs/rastreabilidade/expansao-inventario.md#videoconferencia) | 3 | 1 | 6 | Reuniões |
| [Óticas](../../../docs/rastreabilidade/expansao-inventario.md#oticas) | 111 | 84 | 1.176 | Clientes |
| **Total** | **192** | **142** | **1.524** | **7 ciclos autenticados** |

Além das rotinas de catálogo, a varredura conferiu sete páginas comuns em cada produto, totalizando 49 verificações. O login usou a conta de teste. A recuperação de senha, a conta, a equipe, as permissões, o convite e o suporte foram abertos para verificar os formulários e as opções disponíveis. Em Editais, o teste inicialmente exigia a opção Gerenciar acesso até para o próprio vínculo do administrador. A verificação corrigida abre a ficha de permissões e confere a edição conforme a ação disponível, Consultar ou Gerenciar acesso. Não houve envio de convites ou chamados nem alteração de senha nessa verificação.

Em Videoconferência, duas sessões do Chrome usaram câmera e áudio sintéticos no LiveKit local. O teste verificou admissão, mensagens, busca, pausa, retomada, remoção e o [histórico após o encerramento](chat-encerrado.png). O Windows não disponibilizou o gerenciamento automático de capacidade por CPU. O ensaio não mediu a capacidade de produção.

## Ativação e reversão

| Configuração local | Entradas no catálogo | Serviços de processamento | Saúde e login dos oito originais | Saúde e login dos sete novos |
|---|---:|---:|---|---|
| Homologação conjunta | 15 | 15 | HTTP 200 | HTTP 200 |
| Reversão | 8 | 8 | HTTP 200 | HTTP 404 |

O [resultado estruturado](resultado.json) registra os testes de Advocacia, Logística e Videoconferência, as rotas, os totais por módulo e os códigos de integridade do relatório de testes e das capturas.

## Limites do aceite

Das 1.286 referências de origem, 962 têm uma rota candidata e 324 ainda estão sem rota. A matriz delimita o escopo de 105 referências revisadas. A varredura dos controles não comprova a equivalência de cada operação dos sistemas de origem. Em Logística, permanecem pendentes a leitura física, a importação de NF-e e de pedidos por CSV, o pedido com vários itens e a integração com transportadoras. Os demais módulos ainda exigem validações específicas, incluindo serviços externos e equipamentos reais.

[Matriz das referências](../../../docs/rastreabilidade/expansao-inventario.md) · [Procedimentos e critérios para publicação](../../../docs/rastreabilidade/expansao.md) · [Rodada anterior](../conferencia-cega/homologacao-conjunta.md)
