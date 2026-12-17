# Homologação conjunta local dos sete módulos

**14 de dezembro de 2026 · Cenários técnicos locais aprovados.** A ativação conjunta deixou 15 produtos disponíveis. A reversão restaurou as oito entradas originais. A produção permanece sem publicação.

## Recarga pelo navegador e pelo conector simulado

O ensaio usou uma estação fictícia, duas contas de teste nos fluxos de armazém e mídia sintética na videoconferência. O cliente de teste se conectou ao servidor de Recarga por WebSocket OCPP 1.6 através do proxy local. A equipe cadastrou o motorista e operou a carteira pela interface administrativa no Chrome.

| Etapa | Evidência observada |
|---|---|
| Estação | O filtro por estação e plug encontrou o conector disponível. Usando coordenadas simuladas, o navegador calculou 1,1 km em linha reta. A solicitação abriu com estação e conector selecionados e o monitoramento passou a indicar reserva. |
| Medição | O servidor autorizou a sessão e registrou a leitura inicial de 1.000 Wh, uma amostra de 4 kWh e a leitura final de 6.000 Wh. O consumo de 5 kWh a R$ 2,20 resultou em R$ 11,00. |
| Reenvio | O simulador enviou o término duas vezes. A ficha mostrou uma única cobrança e o conector ficou disponível para outra solicitação. |
| Conta e cartão | O cartão da rede foi vinculado ao motorista. A confirmação de crédito liberou R$ 30,00. A reserva de saque de R$ 25,00 deixou R$ 5,00. O sistema impediu o estorno do crédito comprometido. |
| Saldo insuficiente | A cobrança de R$ 11,00, com cupom de R$ 1,50, excedia o saldo disponível. A baixa foi recusada e o cupom permaneceu disponível. |
| Pagamento e estorno | A rejeição do saque devolveu R$ 25,00. A baixa de R$ 9,50 utilizou o cupom e deixou R$ 20,50. O estorno restaurou os R$ 30,00 e liberou o cupom ainda válido. O histórico conservou a baixa e a contrapartida. |
| Relatório | A consulta combinou dia, estação, conector e e-mail do motorista. O CSV trouxe o cabeçalho e uma única linha, com os mesmos valores do painel. O extrato exibiu o saldo a 390 px sem rolagem lateral. |

[Mapa](recarga-mapa.png) · [Sessão medida](recarga-sessao.png) · [Cobrança liquidada](recarga-cobranca.png) · [Consumo e receitas](recarga-painel.png) · [Extrato no celular](recarga-extrato-celular.png) · [Extrato após estorno](recarga-extrato.png)

A carteira usa um histórico de movimentos com sinal. A aprovação do saque preserva o débito efetuado na reserva. O disponível de hoje considera todo o histórico, inclusive em consultas de períodos anteriores. O relatório de consumo considera a data final da sessão e o estado atual da cobrança. O relatório de recebimentos registra cada baixa e cada estorno pela respectiva data.

## Correções e limites da evidência

- Um cadastro rejeitado podia permanecer no contexto do banco e ser gravado pelo próximo comando válido. A inclusão agora ocorre após as validações. O teste de duplicação de cartões confere a quantidade de registros após a operação seguinte.
- A edição do conector passou a conferir a existência de sessões ativas, preservar o último aviso do equipamento e manter a indisponibilidade informada pelo dispositivo. A tela de sessão passou a apresentar a duração e o consumo gravado. O relatório agrupa as sessões pelo identificador da estação.
- As consultas de login dos testes de Recarga apresentaram falhas intermitentes na leitura da conexão MySQL reutilizada. A reinicialização de conexões reutilizadas também apresentou uma falha em uma das execuções. Três execuções consecutivas com conexões independentes passaram. Os novos testes de aplicação abrem conexões próprias. A aplicação web manteve sua configuração habitual. A causa interna da falha no transporte permanece sem confirmação.
- O teste usa cartão identificador da rede, saldo interno e comprovantes fictícios. A operação com carregador físico, início remoto, adquirente, transferência bancária, mapa viário, acesso individual do motorista e reconciliação após perda de conexão continuam pendentes.

## Regressão conjunta

A solução compilou sem avisos ou erros. Os **489 testes .NET** passaram, sem falhas e sem casos ignorados. O total inclui sete testes de Recarga e OCPP, oito de Advocacia, oito de Logística e três de Videoconferência. Na varredura HTTP, cada um dos sete produtos completou um ciclo de cadastro, consulta, edição e exclusão. A conferência dos formulários de criação verificou a presença e a unicidade dos controles definidos para a tela e para as grades.

| Módulo | Rotinas | Formulários | Controles | Cadastro usado para criar, consultar, editar e excluir |
|---|---:|---:|---:|---|
| [Logística](../../../docs/rastreabilidade/expansao-inventario.md#logistica) | 22 | 17 | 104 | Depositantes |
| [Advocacia](../../../docs/rastreabilidade/expansao-inventario.md#advocacia) | 21 | 17 | 127 | Clientes |
| [Contabilidade](../../../docs/rastreabilidade/expansao-inventario.md#contabilidade) | 17 | 13 | 69 | Empresas |
| [Recarga](../../../docs/rastreabilidade/expansao-inventario.md#recarga) | 20 | 13 | 68 | Estações |
| [Editais](../../../docs/rastreabilidade/expansao-inventario.md#editais) | 5 | 1 | 4 | Alertas |
| [Videoconferência](../../../docs/rastreabilidade/expansao-inventario.md#videoconferencia) | 3 | 1 | 6 | Reuniões |
| [Óticas](../../../docs/rastreabilidade/expansao-inventario.md#oticas) | 111 | 84 | 1.176 | Clientes |
| **Total** | **199** | **146** | **1.554** | **7 ciclos autenticados** |

As 77 verificações de páginas compartilhadas cobriram login, recuperação, segurança da conta, administração, aparência, perfis, equipe, permissões, convites, chamados e auditoria em cada produto. Também foi verificado o cabeçalho do CSV de auditoria com filtros por dia e resultado. Os formulários de configuração foram consultados sem salvar mudanças de aparência ou dados da empresa. A verificação da página de aparência usou a rota direta.

### Advocacia

A agenda manteve o vínculo entre a publicação e a audiência após a edição. O Chrome aplicou filtros combinados e abriu o compromisso a 390 px. No caso de R$ 1.000,00 dividido em três parcelas, o recebimento parcial deixou R$ 800,00 em aberto. A tentativa de repasse acima do valor recebido foi recusada. O repasse de R$ 75,00 e a contrapartida apareceram na posição mensal. A estimativa do caso foi recalculada ao mudar de oito para dez horas.

[Calendário](calendario-juridico.png) · [Agenda no celular](agenda-celular.png) · [Honorários](honorarios-repasse.png) · [Posição mensal](financeiro-mensal.png) · [Extrato](extrato-escritorio.png) · [Custo da hora](custo-hora.png)

### Logística

A conferência cega exigiu nova contagem após a divergência. A recontagem chegou ao operador sem a previsão ou os valores anteriores. A aprovação gerou dois lotes. Na saída, o lote incorreto bloqueou a geração do romaneio. A entrega de cinco unidades e a devolução de duas deixaram 14 unidades físicas e livres.

[Contagem](contagem-operador.png) · [Divergência](conferencia-divergencia.png) · [Recebimento](conferencia-recebida.png) · [Saída](saida-operador.png) · [Conferência de saída](saida-conferida.png) · [Devolução](devolucao-parcial.png)

Na seleção da onda, dois pedidos continuaram marcados após pesquisar e editar. A liberação reservou quatro unidades e consolidou a separação por endereço. A contagem de uma unidade onde eram esperadas duas bloqueou a conclusão. A recontagem permitiu concluir a onda e preservou a divergência no histórico. Em outra onda, duas contas distintas fizeram a separação e a conferência cega.

A 390 px, o cancelamento de uma segunda onda devolveu o pedido à fila. A reserva caiu de seis para quatro unidades, preservando os pedidos da primeira onda. A busca retornou 51 pedidos em três páginas de 25, 25 e 1 registro. A interface recusou a seleção vazia e limitou a seleção a 50 pedidos. O servidor recusou a liberação sem saldo, manteve o rascunho e preservou as quatro unidades reservadas, sem reservar parte dos 50 pedidos.

[Seleção](onda-selecao.png) · [Onda concluída](onda-concluida.png) · [Onda com conferência independente](onda-conferencia-cega.png)

### Videoconferência

Duas sessões do Chrome validaram admissão, áudio e vídeo sintéticos, troca e busca de mensagens, pausa, retomada e remoção. Após o encerramento, o convidado perdeu o acesso e o [histórico da reunião](chat-encerrado.png) ficou disponível apenas para consulta. O LiveKit local informou que o gerenciamento de capacidade por CPU estava indisponível no Windows. O ensaio não mediu capacidade de produção.

## Virada e reversão locais

| Configuração | Entradas | Serviços de processamento | Saúde e login dos oito originais | Saúde e login dos sete novos |
|---|---:|---:|---|---|
| Homologação conjunta | 15 | 15 | HTTP 200 | HTTP 200 |
| Reversão | 8 | 8 | HTTP 200 | HTTP 404 |

As dez referências de Recarga sem rota são a tela de configurações da AGL, o perfil individual do motorista da Apostol e oito telas da LinkChargeHub. Estas abrangem mensagens, versões do aplicativo, feedback, configurações da operação, guias de plataforma e dispositivo, menus e dicionários. O ensaio se limitou aos cenários internos e à comunicação local com o simulador.

A matriz passou de 962 para 981 referências com rota candidata. Das 1.286 referências, 305 permanecem sem rota e 139 têm observações de escopo. Em Recarga, 40 das 50 referências têm correspondência candidata. Cada vínculo precisa de análise de equivalência de campos, permissões e comportamento antes do aceite funcional integral.

[Resultado estruturado e integridade das capturas](resultado.json) · [Matriz](../../../docs/rastreabilidade/expansao-inventario.md) · [Procedimentos e critérios da virada](../../../docs/rastreabilidade/expansao.md) · [Rodada anterior](../agenda-advocacia/homologacao-conjunta.md)
