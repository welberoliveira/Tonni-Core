# Homologação conjunta local dos sete módulos

**14 de dezembro de 2026 · Cenários técnicos locais aprovados.** A configuração de homologação ativou os sete módulos juntos. A reversão manteve os oito originais disponíveis. A publicação em produção continua pendente de aceite funcional e de validação das integrações no ambiente de destino.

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

A varredura inicial detectou dois campos com o mesmo nome em Devoluções. A correção manteve um único campo de quantidade. A entrega reduziu o saldo de 17 para 12 unidades. O retorno de duas elevou o saldo físico e o disponível a **14 unidades**, sem reserva. Um teste adicional no MySQL recusou uma devolução que excederia a quantidade entregue.

[Conferência no celular](saida-operador.png) · [Pedido corrigido](saida-conferida.png) · [Devolução parcial](devolucao-parcial.png)

## Regressão dos sete módulos

A solução e a atualização da interface compilaram sem erros ou avisos. Os **476 testes .NET** passaram sem falhas ou casos ignorados. Os oito testes específicos de Logística fazem parte desse total. A varredura HTTP verificou as rotas, a presença e a unicidade dos campos nos formulários de criação e nos modelos de grade. A seleção dinâmica de pedidos foi verificada no componente de ondas e no navegador.

| Módulo | Rotinas | Formulários | Controles | Cadastro usado para criar, consultar, editar e excluir |
|---|---:|---:|---:|---|
| [Logística](../../../docs/rastreabilidade/expansao-inventario.md#logistica) | 22 | 17 | 104 | Depositantes |
| [Advocacia](../../../docs/rastreabilidade/expansao-inventario.md#advocacia) | 11 | 10 | 55 | Clientes |
| [Contabilidade](../../../docs/rastreabilidade/expansao-inventario.md#contabilidade) | 17 | 13 | 69 | Empresas |
| [Recarga](../../../docs/rastreabilidade/expansao-inventario.md#recarga) | 13 | 9 | 38 | Estações |
| [Editais](../../../docs/rastreabilidade/expansao-inventario.md#editais) | 5 | 1 | 4 | Alertas |
| [Videoconferência](../../../docs/rastreabilidade/expansao-inventario.md#videoconferencia) | 3 | 1 | 6 | Reuniões |
| [Óticas](../../../docs/rastreabilidade/expansao-inventario.md#oticas) | 111 | 84 | 1.176 | Clientes |
| **Total** | **182** | **135** | **1.452** | **7 ciclos autenticados** |

Em Videoconferência, duas sessões do Chrome usaram câmera e áudio sintéticos no LiveKit local. O teste verificou admissão, mensagens, busca, pausa, retomada, remoção e o [histórico após o encerramento](chat-encerrado.png). O Windows não disponibilizou o gerenciamento automático de capacidade por CPU. O ensaio não mediu a capacidade de produção.

## Ativação e reversão

| Configuração local | Entradas no catálogo | Serviços de processamento | Saúde e login dos oito originais | Saúde e login dos sete novos |
|---|---:|---:|---|---|
| Homologação conjunta | 15 | 15 | HTTP 200 | HTTP 200 |
| Reversão | 8 | 8 | HTTP 200 | HTTP 404 |

O [resultado estruturado](resultado.json) registra os testes de Logística e Videoconferência, as rotas, os totais por módulo e os códigos de integridade do relatório de testes e das capturas.

## Limites do aceite

Das 1.286 referências de origem, 931 têm uma rota candidata e 355 ainda estão sem rota. A matriz delimita o escopo de 56 referências revisadas. A varredura dos controles não comprova a equivalência de cada operação dos sistemas de origem. Em Logística, permanecem pendentes a leitura física, a importação de NF-e e de pedidos por CSV, o pedido com vários itens e a integração com transportadoras. Os demais módulos ainda exigem validações específicas, incluindo serviços externos e equipamentos reais.

[Matriz das referências](../../../docs/rastreabilidade/expansao-inventario.md) · [Procedimentos e critérios para publicação](../../../docs/rastreabilidade/expansao.md) · [Rodada anterior](../homologacao-conjunta.md)
