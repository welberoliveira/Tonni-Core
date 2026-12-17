# Homologação conjunta local dos sete módulos

**14 de dezembro de 2026 · Cenários técnicos locais aprovados.** A ativação conjunta deixou 15 produtos disponíveis. A reversão restaurou as oito entradas originais. A produção permanece sem publicação.

## Escritório contábil

O módulo passou de 17 para 27 rotinas. A versão acrescenta o painel do escritório, clientes e fornecedores, contas bancárias, importação de extrato, provisões, cálculo manual de impostos, central de relatórios, balanço patrimonial, posição anual e relatório de impostos. A filial e a permissão financeira delimitam os dados disponíveis.

### Extrato e títulos

| Procedimento no Chrome | Resultado verificado |
|---|---|
| Editar cliente e filtrar por empresa e tipo | A ficha manteve a cidade alterada e apareceu no filtro de clientes. |
| Salvar a prévia de um extrato | Duas linhas ficaram disponíveis para conferência. A conta ainda não tinha movimentos. |
| Confirmar e reenviar o arquivo | A primeira importação registrou R$ 80,75 de crédito e R$ 8,45 de débito. O reenvio foi recusado integralmente. O saldo inicial de R$ 100,00 passou a R$ 172,30. |
| Filtrar créditos por data | O filtro devolveu uma linha. O saldo da conta continuou em R$ 172,30, já descontada a tarifa. |
| Conciliar, tentar cancelar, desfazer e conciliar novamente | A seleção ofereceu o único título compatível. O vínculo apareceu no título e no movimento. O sistema impediu o cancelamento do extrato conciliado. |
| Lançar um débito manual de R$ 12,30 | O saldo ficou em R$ 160,00, com R$ 20,75 em débitos. O extrato ficou legível a 390 px sem rolagem horizontal. |

Em **Conciliação bancária**, os movimentos manuais pendentes oferecem **Abrir**, **Editar** e **Excluir**. Os movimentos de arquivo mostram **Abrir**. Para corrigir o arquivo confirmado, desfaça os vínculos, cancele o lote e importe o extrato corrigido.

[Prévia](extrato-previa.png) · [Extrato importado](extrato-importado.png) · [Movimento conciliado](movimento-conciliado.png) · [Extrato no celular](extrato-contabil-celular.png)

### Escrituração e demonstrativos

- Em uma empresa fictícia, o ensaio gravou uma receita de R$ 130,00 em novembro e uma provisão de R$ 30,00 em dezembro. A posição de abertura do razão em dezembro manteve os R$ 130,00. O balanço mostrou R$ 130,00 em cada lado e diferença zero.
- O painel de três meses mostrou R$ 100,00 de resultado, R$ 160,00 de saldo bancário e dois movimentos a conciliar. O diário mostrou R$ 160,00 de débitos e R$ 160,00 de créditos. A DRE exibiu R$ 100,00. O teste comparou as linhas do CSV e as células numéricas das abas de dados e totais do Excel.
- O fechamento de dezembro bloqueou um estorno. A posição do exercício informou uma competência fechada de doze. A reabertura com motivo permitiu estornar a provisão e o resultado voltou a R$ 130,00.
- Para janeiro de 2027, a equipe criou um centro de nível 2 e distribuiu um débito de R$ 120,00 entre créditos de R$ 80,00 e R$ 40,00. O diário preservou o centro escolhido. A contrapartida inverteu todas as partidas. O balancete apresentou R$ 240,00 de cada lado e saldo zero em cada uma das três contas.
- Na simulação de imposto, 2,5% sobre R$ 101,00 produziu R$ 2,53 após arredondamento. Com dedução de R$ 0,50, o relatório mostrou R$ 2,03, com a obrigação vinculada concluída.

[Painel](painel-escritorio.png) · [Balanço](balanco-patrimonial.png) · [DRE](dre-contabil.png) · [Posição anual](exercicio-contabil.png) · [Impostos](impostos-apurados.png) · [Partidas adicionais](partidas-adicionais.png) · [Balancete após o estorno](balancete-estornado.png)

### Cobertura dos cadastros

O teste HTTP criou, consultou, alterou e excluiu por arquivamento uma ficha em cada uma das 17 rotinas editáveis. Conferiu os links de edição e exclusão na lista e na ficha, o incremento da versão, a saída da lista ativa e a integridade dos anexos após editar o extrato e o documento.

| Grupo | Cadastros editáveis ensaiados |
|---|---|
| Escrituração | Empresas, terceiros, centros de custo e plano de contas |
| Financeiro | Contas bancárias, títulos, conciliação, importação em revisão e provisões |
| Fiscal e pessoal | Impostos em rascunho, notas, obrigações, documentos, folha, patrimônio e cadastro de SPED |
| Fechamentos | Fechamento em rascunho |

O 18º formulário cria lançamentos contabilizados. A correção ocorre por estorno. A presença de cadastro de SPED, folha e nota fiscal não comprova geração de arquivos, processamento de folha ou emissão fiscal.

### Problemas encontrados e correções

- A conciliação anterior aceitava títulos de mesmo valor e empresa sem conferir o sentido do movimento. A consulta e o comando agora exigem crédito para recebimento e débito para pagamento. O vínculo também impede nova conciliação do título e sua reabertura até a desconciliação.
- O cálculo contábil anterior cortava a consulta em 30 mil lançamentos. Os demonstrativos agora usam todo o conjunto aplicável e respeitam a data de corte. O ensaio verificou a composição e os saldos em pequenas amostras. Não houve teste de carga com 30 mil lançamentos.
- A compilação da primeira interface encontrou conflito entre um nome local e uma diretiva Razor. Os dois componentes foram corrigidos. A conferência do Excel passou a comparar as células por valor numérico, mantendo a verificação das duas abas.
- A gravação de empresas fictícias pelo Chrome expôs uma suposição no teste antigo de estorno. A verificação agora exige os dois saldos zerados da empresa do ensaio e confere separadamente o equilíbrio dos débitos e créditos consolidados, sem duplicar subtotais.

Os 13 testes de Contabilidade incluem a recusa de arquivos inválidos, conflitos entre períodos, cancelamento integral do extrato, integridade das referências, limites da hierarquia, estorno de partidas múltiplas e isolamento de permissões e filiais. Os novos casos de integração usam conexões próprias ao MySQL fictício devido à instabilidade intermitente da reutilização observada na rodada anterior. A aplicação web manteve a configuração normal.

## Regressão conjunta

A solução compilou sem avisos ou erros. Os **500 testes .NET** passaram, sem falhas e sem casos ignorados. O total inclui 13 testes de Contabilidade, sete testes de Recarga e OCPP, oito de Advocacia, oito de Logística e três de Videoconferência. Na varredura HTTP, cada um dos sete produtos completou um ciclo de cadastro, consulta, edição e exclusão. A conferência dos formulários de criação verificou a presença e a unicidade dos controles definidos para a tela e para as grades.

| Módulo | Rotinas | Formulários | Controles | Cadastro usado para criar, consultar, editar e excluir |
|---|---:|---:|---:|---|
| [Logística](../../../docs/rastreabilidade/expansao-inventario.md#logistica) | 22 | 17 | 104 | Depositantes |
| [Advocacia](../../../docs/rastreabilidade/expansao-inventario.md#advocacia) | 21 | 17 | 127 | Clientes |
| [Contabilidade](../../../docs/rastreabilidade/expansao-inventario.md#contabilidade) | 27 | 18 | 123 | Empresas |
| [Recarga](../../../docs/rastreabilidade/expansao-inventario.md#recarga) | 20 | 13 | 68 | Estações |
| [Editais](../../../docs/rastreabilidade/expansao-inventario.md#editais) | 5 | 1 | 4 | Alertas |
| [Videoconferência](../../../docs/rastreabilidade/expansao-inventario.md#videoconferencia) | 3 | 1 | 6 | Reuniões |
| [Óticas](../../../docs/rastreabilidade/expansao-inventario.md#oticas) | 111 | 84 | 1.176 | Clientes |
| **Total** | **209** | **151** | **1.608** | **7 ciclos gerais** |

O teste específico dos 17 cadastros de Contabilidade inclui Empresas, também verificada na rotina geral. No conjunto, foram 24 ciclos de gravação HTTP em 23 cadastros diferentes, além dos testes no Chrome.

As 77 verificações de páginas compartilhadas cobriram login, recuperação, segurança da conta, administração, aparência, perfis, equipe, permissões, convites, chamados e auditoria em cada produto. Também foi verificado o cabeçalho do CSV de auditoria com filtros por dia e resultado. Os formulários de configuração foram consultados sem salvar mudanças de aparência ou dados da empresa. A verificação da página de aparência usou a rota direta.

### Recarga

O conector OCPP 1.6 simulado repetiu o encerramento de uma sessão de 5 kWh a R$ 2,20. Foi gerada uma única cobrança de R$ 11,00. O sistema impediu o uso de saldo reservado e preservou o cupom ao recusar a baixa. Após rejeitar o saque, o pagamento com desconto consumiu R$ 9,50 e o estorno recompôs os R$ 30,00 da carteira. A consulta de consumo e o CSV filtrado coincidiram. O mapa calculou 1,1 km em linha reta com coordenadas simuladas.

[Mapa](recarga-mapa.png) · [Sessão medida](recarga-sessao.png) · [Cobrança liquidada](recarga-cobranca.png) · [Consumo e receitas](recarga-painel.png) · [Extrato no celular](recarga-extrato-celular.png) · [Extrato após estorno](recarga-extrato.png)

### Advocacia

A agenda manteve o vínculo entre a publicação e a audiência após a edição. O Chrome aplicou filtros combinados e abriu o compromisso a 390 px. No caso de R$ 1.000,00 dividido em três parcelas, o recebimento parcial deixou R$ 800,00 em aberto. A tentativa de repasse acima do valor recebido foi recusada. O repasse de R$ 75,00 e a contrapartida apareceram na posição mensal. A estimativa do caso foi recalculada ao mudar de oito para dez horas.

[Calendário](calendario-juridico.png) · [Agenda no celular](agenda-celular.png) · [Honorários](honorarios-repasse.png) · [Posição mensal](financeiro-mensal.png) · [Extrato](extrato-escritorio.png) · [Custo da hora](custo-hora.png)

### Logística

A conferência cega exigiu nova contagem após a divergência. A recontagem chegou ao operador sem a previsão ou os valores anteriores. A aprovação gerou dois lotes. Na saída, o lote incorreto bloqueou a geração do romaneio. A entrega de cinco unidades e a devolução de duas deixaram 14 unidades físicas e livres.

[Contagem](contagem-operador.png) · [Divergência](conferencia-divergencia.png) · [Recebimento](conferencia-recebida.png) · [Saída](saida-operador.png) · [Conferência de saída](saida-conferida.png) · [Devolução](devolucao-parcial.png)

Na seleção da onda, dois pedidos continuaram marcados após pesquisar e editar. A liberação reservou quatro unidades e consolidou a separação por endereço. A contagem de uma unidade onde eram esperadas duas bloqueou a conclusão. A recontagem permitiu concluir a onda e preservou a divergência no histórico. Em outra onda, duas contas distintas fizeram a separação e a conferência cega.

A 390 px, o cancelamento de uma segunda onda devolveu o pedido à fila. A reserva caiu de seis para quatro unidades, preservando os pedidos da primeira onda. A busca de 51 pedidos produziu três páginas de 25, 25 e um registro. A interface limitou a seleção a 50. O servidor recusou a liberação sem saldo, manteve o rascunho e preservou as quatro unidades reservadas, sem reservar parte dos 50 pedidos.

[Seleção](onda-selecao.png) · [Onda concluída](onda-concluida.png) · [Onda com conferência independente](onda-conferencia-cega.png)

### Videoconferência

Duas sessões do Chrome validaram admissão, áudio e vídeo sintéticos, troca e busca de mensagens, pausa, retomada e remoção. Após o encerramento, o convidado perdeu o acesso e o [histórico da reunião](chat-encerrado.png) ficou disponível apenas para consulta. O LiveKit local informou que o gerenciamento de capacidade por CPU estava indisponível no Windows. O ensaio não mediu capacidade de produção.

## Virada e reversão locais

| Configuração | Entradas | Serviços de processamento | Saúde e login dos oito originais | Saúde e login dos sete novos |
|---|---:|---:|---|---|
| Homologação conjunta | 15 | 15 | HTTP 200 | HTTP 200 |
| Reversão | 8 | 8 | HTTP 200 | HTTP 404 |

## Cobertura e limites do aceite

A matriz passou de 981 para 1.005 referências com rota candidata. Das 1.286 referências, 281 ainda não têm rota. Há 172 observações delimitando o escopo dos vínculos e das lacunas.

| Segmento | Referências | Com rota candidata | Sem rota |
|---|---:|---:|---:|
| Logística | 246 | 118 | 128 |
| Advocacia | 123 | 73 | 50 |
| Contabilidade | 140 | 109 | 31 |
| Recarga | 50 | 40 | 10 |
| Editais | 28 | 19 | 9 |
| Videoconferência | 31 | 23 | 8 |
| Óticas | 668 | 623 | 45 |
| **Total** | **1.286** | **1.005** | **281** |

Em Contabilidade, 17 referências sem rota são do DotCompany, quatro do FullContab e dez do Orizon. Entre as pendências estão o vínculo entre cliente e contador, a importação da carteira, a emissão de notas, o encontro de contas, o cadastro de produtos e serviços e as opções administrativas de backup e configuração. Também restam funcionalidades em telas já associadas, entre elas a transferência do resultado no encerramento anual, a automação dos tributos e os formatos específicos dos fornecedores.

Os dados da demonstração são fictícios. A conclusão vale para os cenários locais descritos. A impressão para PDF depende do navegador. As integrações fiscais e bancárias, o carregador físico, a capacidade de mídia e a consulta a fontes públicas ao vivo ficaram fora desta rodada. O aceite funcional completo depende da avaliação das lacunas e das integrações no ambiente alvo. Nenhum serviço de produção foi ativado.

[Resultado estruturado e integridade das capturas](resultado.json) · [Matriz](../../../docs/rastreabilidade/expansao-inventario.md) · [Procedimentos e critérios da virada](../../../docs/rastreabilidade/expansao.md) · [Rodada de Recarga](../operacao-recarga/homologacao-conjunta.md)
