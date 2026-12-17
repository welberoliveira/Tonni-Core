# Homologação conjunta local dos sete módulos

**14 de dezembro de 2026 · Ondas de separação, frota, Editais e Óticas**

As [ondas de separação no Chrome](#armazém-ondas-de-separação-e-entregas) passaram nos cenários de seleção, liberação, divergência, recontagem e cancelamento. Também passou a verificação dos 51 pedidos distribuídos em três páginas. A homologação técnica local se limita aos cenários descritos neste relatório. A publicação em produção permanece pendente. Os sete produtos entram juntos no catálogo de homologação. A configuração original conserva os oito produtos anteriores.

## Frota em Logística

A rodada adicionou 21 rotinas, das quais 17 têm formulário de cadastro e quatro são consultas. Veículos e manutenção receberam novos campos. Em Logística, a varredura HTTP passou de 104 para 380 controles de criação.

| Etapa verificada | Resultado observado |
|---|---|
| Motorista | O operador pôde reservar pelo nome sem ver CPF, CNH ou anexos. A equipe sem financeiro não abriu o resultado nem o cadastro de receitas e despesas. |
| Cadastro de veículo | O sistema rejeitou a mesma placa com hífen e caixa diferentes. A tentativa de liberar um veículo em uso ou alterar manualmente a leitura confirmada foi recusada. |
| Reserva | O teste rejeitou horários coincidentes para o motorista ou veículo e permitiu a troca no mesmo minuto do término da reserva anterior. |
| Viagem e checklist | A reserva preencheu o formulário da viagem. A confirmação da saída vinculou o veículo e a reserva. O teste integrado recusou uma saída sem aprovação obrigatória, com KM divergente ou anterior à inspeção. |
| Romaneio | A expedição com um veículo em viagem foi recusada e o mesmo veículo pôde ser usado depois do retorno. A entrega liberou o veículo. |
| Combustível | A primeira carga de 20 L iniciou a medição em 100 km. Foram incluídos 10 L na carga parcial e 20 L ao completar em 340 km. Os 240 km divididos por 30 L produziram 8 km/L. O alerta abaixo da meta de 9 km/L ficou disponível no CSV filtrado. |
| Retorno | A tentativa com 330 km após a leitura de 340 km foi recusada. A leitura de 360 km concluiu o percurso de 260 km, encerrou a reserva e liberou o veículo. |
| Resultado | A R$ 3,50 por km, a receita somou R$ 910,00. As três cargas de 50 L no total custaram R$ 225,00 após o desconto de 10%. Com R$ 32,00 de pedágio, o resultado foi R$ 653,00. |
| Vencimentos | O veículo com 360 km ultrapassou o limite de revisão de 300 km. O alerta levou à ficha correta em tela de 390 px. |
| Pneus, seguros e documentos | A suíte verificou a ocupação de posição, o desgaste na remoção, a vigência da apólice, o vínculo ao veículo, os descontos, os pagamentos internos e os prazos. |

Durante a revisão, os cartões de totais apareciam desalinhados e o cabeçalho fixo cobria o primeiro total no celular. O ensaio agora compara a altura inicial dos cartões no desktop, verifica a largura da página e registra a consulta em 390 px.

[Saída da viagem](viagem-saida.png) · [Consumo](frota-consumo.png) · [Resultado](frota-resultado.png) · [Histórico do veículo](frota-historico.png) · [Vencimentos no celular](frota-vencimentos-celular.png) · [Consumo no celular](frota-consumo-celular.png)

### Cadastros da frota

A varredura verificou criação, leitura, botões de alteração e exclusão na lista e na ficha, edição, incremento de versão, arquivamento e saída da lista ativa nos fluxos abaixo. As exclusões dos testes usam registros identificados pelo próprio ensaio e respeitam os vínculos em ordem inversa.

- Veículo, motorista, reserva, viagem, tipo de checklist e checklist.
- Posto, combustível, abastecimento, leitura com anexo, categoria financeira ou de serviço, lançamento, manutenção e pneu.
- Multa, documento do veículo, seguro, sinistro e lembrete.

## Regressão conjunta

A solução e o ajuste final da página de Editais compilaram sem avisos ou erros. Os **511 testes .NET** passaram, sem falhas e sem casos ignorados. O total inclui 13 testes de Contabilidade, sete testes de Recarga e OCPP, oito de Advocacia, 17 de Logística, dos quais nove específicos da frota, nove de Editais, cinco de Óticas e três de Videoconferência. Na varredura HTTP, cada um dos sete produtos completou um ciclo de cadastro, consulta, edição e exclusão. A conferência dos formulários de criação verificou a presença e a unicidade dos controles definidos para a tela e para as grades.

| Módulo | Rotinas | Formulários | Controles | Cadastros distintos com CRUD |
|---|---:|---:|---:|---|
| [Logística](../../../docs/rastreabilidade/expansao-inventario.md#logistica) | 43 | 34 | 380 | 33 |
| [Advocacia](../../../docs/rastreabilidade/expansao-inventario.md#advocacia) | 21 | 17 | 127 | 17 |
| [Contabilidade](../../../docs/rastreabilidade/expansao-inventario.md#contabilidade) | 27 | 18 | 123 | 17 |
| [Recarga](../../../docs/rastreabilidade/expansao-inventario.md#recarga) | 20 | 13 | 68 | 12 |
| [Editais](../../../docs/rastreabilidade/expansao-inventario.md#editais) | 5 | 1 | 4 | 1 |
| [Videoconferência](../../../docs/rastreabilidade/expansao-inventario.md#videoconferencia) | 3 | 1 | 6 | 1 |
| [Óticas](../../../docs/rastreabilidade/expansao-inventario.md#oticas) | 111 | 84 | 1.176 | 84 |
| **Total** | **230** | **168** | **1.884** | **165** |

A varredura autenticada executou **169 ciclos de criação, leitura, edição e exclusão em 165 cadastros distintos**. A repetição de quatro cadastros verificou o retorno à busca e à página filtrada. O [resultado detalhado](resultado.json) identifica os cadastros de cada ciclo em `verificacaoHttp[].ciclosCrud`. A varredura usa os formulários HTML e confere a persistência. O teste visual no Chrome cobre os fluxos especificados nas seções abaixo. Os ciclos usam dados válidos e não esgotam todas as combinações de campos.

Três formulários criam operações com regras próprias. A transferência de endereço confirmada muda a localização e preserva o histórico. O lançamento contábil confirmado exige estorno. A sessão de recarga passa pelas ações de controle da operação. Esses três formulários entram na contagem de campos e ficam fora do total de cadastros editáveis.

As 77 verificações de páginas compartilhadas cobriram login, recuperação, segurança da conta, administração, aparência, perfis, equipe, permissões, convites, chamados e auditoria em cada produto. Também foi verificado o cabeçalho do CSV de auditoria com filtros por dia e resultado. Os formulários de configuração foram consultados sem salvar mudanças de aparência ou dados da empresa. A verificação da página de aparência usou a rota direta.

### Óticas

O exame exigia um profissional, mas a lista ficava vazia para o técnico com acesso clínico. A seleção agora oferece o nome e o identificador dos profissionais ativos da filial para os campos dos formulários aos quais o usuário tem acesso. O servidor recusa um profissional inativo e a consulta à ficha da equipe continua restrita à gestão.

O teste HTTP confirmou o bloqueio da ficha e da API (HTTP 403), a ausência de um marcador privado do cadastro na tela e a gravação de exames e receitas. A suíte .NET confirmou a inativação de um profissional e a revogação do acesso clínico. O ensaio devolveu o vínculo às permissões anteriores.

No Chrome, o teste associou uma profissional a um cliente, editou a cidade, confirmou a permanência do vínculo e arquivou os dois registros de teste.

[Ficha de cliente](oticas-cliente.png) · [Ficha no celular](oticas-celular.png)

### Editais

A primeira consulta de atas devolveu HTTP 503. A chamada direta ao mesmo endereço público retornou HTTP 200 em 8,01 segundos, acima dos oito segundos disponíveis para receber os cabeçalhos. O limite do cliente de consultas públicas passou a 25 segundos. A consulta foi repetida com a aplicação recompilada.

A busca avançada permite combinar objeto, processo, órgão, município, situação publicada e prazo para envio de propostas. A ordenação usa a data de publicação, o encerramento ou o órgão. Os critérios aplicam-se à página recebida e seguem na paginação, no detalhe e no CSV. A falta de prazo conhecido exclui a publicação dos filtros de prazo. Os testes automatizados conferiram fusos, textos com acentos, registros sem data e rejeição de critérios inválidos. A situação oficial pode continuar como divulgada após o fim das propostas.

A repetição pela interface pública do Tonni passou sem credenciais. A consulta de 1º e 2 de junho de 2026 devolveu identificador, link e detalhe da contratação e CSV. O teste comparou a sequência de identificadores da página com o arquivo após ordenar por publicação e filtrar propostas encerradas. O filtro por CNPJ na consulta de atas de 1º de junho de 2025 e a exportação de contratos de 1º e 2 de junho de 2025 corresponderam aos órgãos pesquisados. O ensaio confirma os resultados dessas consultas. Ele não mede disponibilidade contínua de cada fonte individual.

Durante o ensaio com os novos filtros, o link para a contratação era gerado com endereço vazio. A correção preservou a identificação da contratação e os parâmetros da busca. No Chrome, a tentativa de pesquisar mais de 31 dias conservou os critérios para correção e foi possível mudar para a consulta de atas.

[Busca avançada](editais-avancado.png) · [Filtros no celular](editais-celular.png)

### Contabilidade

No Chrome, a equipe importou um extrato, conferiu a prévia, conciliou um movimento e testou os bloqueios para desfazer a importação. O saldo no celular foi de R$ 160,00. O teste comparou a DRE de R$ 100,00 na tela e nas exportações para CSV e Excel. Conferiu a obrigação criada a partir de um imposto, as partidas adicionais e o estorno com saldo zero nas três contas envolvidas.

[Prévia](extrato-previa.png) · [Extrato importado](extrato-importado.png) · [Movimento conciliado](movimento-conciliado.png) · [Extrato no celular](extrato-contabil-celular.png)

[Painel](painel-escritorio.png) · [Balanço](balanco-patrimonial.png) · [DRE](dre-contabil.png) · [Posição anual](exercicio-contabil.png) · [Impostos](impostos-apurados.png) · [Partidas adicionais](partidas-adicionais.png) · [Balancete após o estorno](balancete-estornado.png)

### Recarga

O conector OCPP 1.6 simulado repetiu o encerramento de uma sessão de 5 kWh a R$ 2,20. Foi gerada uma única cobrança de R$ 11,00. O sistema impediu o uso de saldo reservado e preservou o cupom ao recusar a baixa. Após rejeitar o saque, o pagamento com desconto consumiu R$ 9,50 e o estorno recompôs os R$ 30,00 da carteira. A consulta de consumo e o CSV filtrado coincidiram. O mapa calculou 1,1 km em linha reta com coordenadas simuladas.

[Mapa](recarga-mapa.png) · [Sessão medida](recarga-sessao.png) · [Cobrança liquidada](recarga-cobranca.png) · [Consumo e receitas](recarga-painel.png) · [Extrato no celular](recarga-extrato-celular.png) · [Extrato após estorno](recarga-extrato.png)

### Advocacia

A agenda manteve o vínculo entre a publicação e a audiência após a edição. O Chrome aplicou filtros combinados e abriu o compromisso a 390 px. No caso de R$ 1.000,00 dividido em três parcelas, o recebimento parcial deixou R$ 800,00 em aberto. A tentativa de repasse acima do valor recebido foi recusada. O repasse de R$ 75,00 e a contrapartida apareceram na posição mensal. A estimativa do caso foi recalculada ao mudar de oito para dez horas.

[Calendário](calendario-juridico.png) · [Agenda no celular](agenda-celular.png) · [Honorários](honorarios-repasse.png) · [Posição mensal](financeiro-mensal.png) · [Extrato](extrato-escritorio.png) · [Custo da hora](custo-hora.png)

### Armazém, ondas de separação e entregas

Na onda concluída, a ficha exibiu as duas ações de manutenção desabilitadas. Em rascunho, o servidor permitiu a edição e a exclusão.

O teste HTTP do armazém verificou 13 cadastros editáveis, incluindo o recebimento, o pedido, a onda e a devolução. O arquivamento do recebimento zerou o estoque dessa entrada. Em outro lote, a entrega de cinco das 15 unidades manteve dez em estoque após a exclusão de um rascunho de devolução de duas unidades.

A conferência cega exigiu nova contagem após a divergência. A recontagem chegou ao operador sem a previsão ou os valores anteriores. A aprovação gerou dois lotes. Na saída, o lote incorreto bloqueou a geração do romaneio. A entrega de cinco unidades e a devolução de duas deixaram 14 unidades físicas e livres.

[Contagem](contagem-operador.png) · [Divergência](conferencia-divergencia.png) · [Recebimento](conferencia-recebida.png) · [Saída](saida-operador.png) · [Conferência de saída](saida-conferida.png) · [Devolução](devolucao-parcial.png)

Na seleção da onda, dois pedidos continuaram marcados após pesquisar e editar. A liberação reservou quatro unidades e consolidou a separação por endereço. A contagem de uma unidade onde eram esperadas duas bloqueou a conclusão. A recontagem permitiu concluir a onda e preservou a divergência no histórico. Em outra onda, duas contas distintas fizeram a separação e a conferência cega.

A 390 px, o cancelamento de uma segunda onda devolveu o pedido à fila. A reserva caiu de seis para quatro unidades, preservando os pedidos da primeira onda. A busca de 51 pedidos produziu três páginas de 25, 25 e um registro. A interface limitou a seleção a 50. O servidor recusou a liberação sem saldo, manteve o rascunho e preservou as quatro unidades reservadas, sem reservar parte dos 50 pedidos.

[Seleção](onda-selecao.png) · [Onda concluída](onda-concluida.png) · [Onda com conferência independente](onda-conferencia-cega.png)

### Videoconferência

Duas sessões do Chrome validaram admissão, áudio e vídeo sintéticos, troca e busca de mensagens, pausa, retomada e remoção. Após o encerramento, o convidado perdeu o acesso e o [histórico da reunião](chat-encerrado.png) ficou disponível apenas para consulta. O LiveKit local informou que o gerenciamento de capacidade por CPU estava indisponível no Windows. O ensaio não mediu capacidade de produção.

## Backup, migração e recuperação

O ensaio usou uma cópia consistente da base fictícia extraída durante a rodada. Os totais a seguir pertencem ao instante da cópia. As gravações de teste posteriores ficam fora desse conjunto. Para cada módulo, o serviço de processamento gerou um backup e refez a leitura em tabelas temporárias, conferindo as referências.

| Módulo | Tabelas | Linhas | Anexos no banco | Arquivos de chaves | Objetos externos simulados | Chaves estrangeiras |
|---|---:|---:|---:|---:|---:|---:|
| Editais | 52 | 209 | 0 | 1 | 1 | 77 |
| Logística | 52 | 2.274 | 1 | 1 | 1 | 77 |
| Óticas | 52 | 263 | 0 | 1 | 1 | 77 |
| Advocacia | 52 | 424 | 0 | 1 | 1 | 77 |
| Contabilidade | 52 | 582 | 12 | 1 | 1 | 77 |
| Recarga | 52 | 934 | 0 | 1 | 1 | 77 |
| Videoconferência | 52 | 293 | 0 | 1 | 1 | 77 |
| **Total por produto** | 364 | 4.979 | 13 | 7 | 7 | 539 |

Em outra instância de MySQL, a versão 14 foi simulada com as tabelas compartilhadas e específicas anteriores, sem as 21 tabelas de registro, evento e anexo dos sete módulos. A migração gerou a versão 15. Após restaurar os backups, as somas de verificação das 365 tabelas coincidiram com as da origem, incluindo a tabela de versão compartilhada. A migração foi reaplicada aos dados restaurados sem alterar as somas ou as versões.

Os objetos binários fictícios foram comparados byte a byte. Os arquivos de chave foram conferidos por SHA-256. A origem de objetos foi simulada em loopback. O ensaio não mede tempo de recuperação em produção nem usa uma cópia histórica real da versão 14. O serviço de recuperação usou a primeira compilação desta rodada. Os ajustes posteriores de filtros e de escolha de profissionais não alteraram o código de backup nem o esquema. O resultado estruturado registra separadamente as assinaturas das duas compilações.

## Virada e reversão locais

| Configuração | Entradas | Serviços de processamento | Saúde e login dos oito originais | Saúde e login dos sete novos |
|---|---:|---:|---|---|
| Homologação conjunta | 15 | 15 | HTTP 200 | HTTP 200 |
| Reversão | 8 | 8 | HTTP 200 | HTTP 404 |

### Avisos de execução

O Entity Framework registrou avisos de mapeamento de três entidades de oficina que o modelo de outros segmentos ignora. A aplicação também registrou a prevenção de cache em respostas com proteção de formulários. Esses avisos são de execução. As evidências da compilação e os resultados dos fluxos foram conferidos separadamente.

## Cobertura e limites do aceite

A matriz passou de 1.005 para 1.043 referências com rota candidata. A revisão de 69 referências de Logística registrou 34 vínculos novos e retirou um vínculo indevido. A referência ao aplicativo do motorista agora consta como pendente. O catálogo de veículos não cobre esse aplicativo. A busca avançada de Editais recebeu cinco vínculos parciais. A matriz contém 246 observações de escopo.

| Segmento | Referências | Com rota candidata | Sem rota |
|---|---:|---:|---:|
| Logística | 246 | 151 | 95 |
| Advocacia | 123 | 73 | 50 |
| Contabilidade | 140 | 109 | 31 |
| Recarga | 50 | 40 | 10 |
| Editais | 28 | 24 | 4 |
| Videoconferência | 31 | 23 | 8 |
| Óticas | 668 | 623 | 45 |
| **Total** | **1.286** | **1.043** | **243** |

A cobertura funcional ainda depende de examinar os vínculos parciais e as 243 referências sem rota. Em Logística, ainda faltam o aplicativo dedicado, leitura por equipamento físico, rastreamento GPS e integrações fiscais e de transporte. O checklist registra o resultado geral. A jornada informada no cadastro não gera apuração automática. Pagamentos e parcelamentos de frota são registros internos. A aprovação de produção exige homologação das integrações e dos fluxos aplicáveis no ambiente de destino.

[Resultado estruturado e integridade das capturas](resultado.json) · [Matriz](../../../docs/rastreabilidade/expansao-inventario.md) · [Procedimentos e critérios da virada](../../../docs/rastreabilidade/expansao.md) · [Rodada de Contabilidade](../escritorio-contabil/homologacao-conjunta.md)
