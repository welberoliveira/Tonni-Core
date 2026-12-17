# Homologação conjunta local dos sete módulos

**15 de dezembro de 2026 · Consultas de Advocacia, ondas de separação e reversão dos sete módulos**

**Resultado técnico local aprovado nos cenários executados.** O catálogo ativou os sete módulos juntos, mantendo os oito anteriores. A reversão retirou os sete e conservou o acesso aos demais. O ensaio usou dados fictícios em ambiente local, além das consultas públicas em Editais. Não houve publicação em produção.

A regressão .NET aprovou **692 de 692 testes**. Os **17 testes JavaScript** de rastreio e de privacidade também passaram. A verificação HTTP percorreu **353 rotinas**, **240 formulários** e **2.735 controles**. Foram 241 ciclos de criação, consulta, edição e exclusão em 237 cadastros. As 1.286 referências da [matriz de cobertura](#cobertura-e-limites-do-aceite) têm uma rota candidata. Esta entrega reúne 207 capturas, os resultados por módulo e os limites do aceite.

**Ondas de separação.** Os 14 resultados comparáveis coincidiram nas duas execuções no Chrome. A rodada conjunta confirmou também a conferência independente com duas contas. Veja a [seleção de pedidos](onda-selecao.png), o [bloqueio por validade](onda-validade.png), o [cancelamento no celular](onda-cancelada-celular.png) e a [onda concluída](onda-concluida.png).

[Todos os cenários de ondas](#ondas-de-separação-no-chrome) · [Totais por módulo](#regressão-conjunta) · [Ativação e reversão](#virada-e-reversão-locais) · [Limites do aceite](#cobertura-e-limites-do-aceite) · [Consultas de Advocacia](#consultas-de-advocacia)

## Consultas de Advocacia

O escritório ganhou três páginas específicas. O ensaio usou clientes e processos fictícios. As consultas externas de pessoas e veículos usaram um simulador na mesma máquina. A leitura de arquivos, a transcrição e a geração de respostas usaram os modelos locais. As três páginas têm testes próprios e ficam fora da contagem dos formulários comuns do catálogo.

| Fluxo | Resultado no navegador |
|---|---|
| [Terceiros](pesquisa-partes.png) | A busca por nome sem acento e por CPF recuperou os processos da filial. A mesma causa apareceu uma vez quando cliente e parte correspondiam ao termo. |
| [Inscrição da OAB](pesquisa-oab-celular.png) | A busca usou número e UF para escolher o monitoramento aprovado. Uma consulta sem correspondência apresentou o estado vazio. |
| [Consulta com fonte](pesquisa-fonte-celular.png) | O administrador confirmou o envio do critério ao simulador. Ausência de resultados e indisponibilidade são tratadas separadamente. |
| [Veículos por processo](veiculos-inconsistente-celular.png) | A seleção recuperou o documento do cliente. O teste mudou o processo e verificou a recusa de um documento divergente antes da gravação. |
| [Retorno informado](veiculos-retorno.png) | O administrador conferiu origem, data e dados do veículo. O navegador testou também o retorno do simulador. |
| [Histórico](veiculos-historico-celular.png) | O filtro restringiu os resultados ao cliente. A retirada preservou o registro de auditoria. |
| [Contexto da dúvida](duvidas-contexto.png) | Os processos disponíveis acompanharam o cliente. A troca retirou o processo anterior e o histórico da conversa. |
| [Texto da imagem](duvidas-imagem-celular.png) | O leitor recuperou a indicação da sala sete do PNG. As provas também incluíram TXT, DOCX e PDF digitalizado. |
| [Transcrição](duvidas-audio-celular.png) | Uma voz sintética em português permitiu verificar a transcrição de um WAV antes de enviar a pergunta. |
| [Primeira resposta](duvidas-resposta-celular.png) | O modelo respondeu à pergunta sobre a sala da reunião no visor de 390 px. A resposta aparece como rascunho para revisão. |
| [Conversa](duvidas-conversa.png) | O ensaio enviou uma pergunta por Enter e conferiu a continuidade do diálogo por dois turnos. |
| [Resposta com processo](duvidas-processo.png) | A resposta incluiu o tribunal do processo selecionado na prévia. O assistente não executa atos nem altera cadastros. |

**Falhas e correções.** O teste de OAB tentava aprovar um monitoramento sem solicitar revisão. A preparação passou a respeitar as etapas do cadastro. No Chrome, o teste de leitura considerava um alerta oculto do suporte. A verificação passou a observar o resultado da área do assistente. Isso expôs uma falha de execução no Windows. A biblioteca nativa procurava a variável `PATH`, ausente no processo isolado. O leitor agora recebe apenas o caminho de sistema necessário. Os ensaios seguintes confirmaram a leitura e a inferência reais.

**Limites.** Os oito testes de pesquisa e os seis do assistente integram a regressão. As quatro verificações no Chrome coincidiram no ensaio jurídico, na repetição com ondas e na execução conjunta. O teste confirma o processamento dos exemplos e o isolamento dos acessos. Cabe ao escritório avaliar precisão, sigilo e uso dos rascunhos. O ensaio não consultou cadastros reais de terceiros nem enviou material jurídico a um serviço de IA externo. Consulte a [configuração, as amostras e os limites](../../../docs/rastreabilidade/consultas-advocacia.md).

## Consultas de Editais

O cartão de Editais e os atalhos da gestão levam à consulta pública. A barra de navegação separa a busca de oportunidades, a consulta por identificador da sessão e a pesquisa de atas de registro de preços. As duas novas páginas são de leitura. Os totais de formulários e controles do catálogo de gestão não incluem esses dois formulários públicos.

| Etapa | Resultado verificado |
|---|---|
| [Ata existente](ata-sessao.png) | A colagem no primeiro campo distribuiu o identificador pelas cinco partes. O serviço comparou o código recebido com o cabeçalho da [ata publicada pelo SIASGnet](https://www2.comprasnet.gov.br/siasgnet-sp/consultarAta.do?method=visualizarAta&codigoAta=15242) e apresentou o link oficial. |
| [Ata ausente em 390 px](ata-ausente-celular.png) | O SIASGnet devolveu a mensagem de ausência para cinco blocos de zeros. Limpar removeu os cinco valores. O sistema recusou códigos incompletos antes de enviar a consulta. |
| [Exclusivo ME](oportunidades-me.png) | Na troca rápida de SP para MG, o município anterior foi descartado. A pesquisa de Belo Horizonte na ordem dos mais antigos trouxe processos marcados na fonte. O CSV conservou a ordem dos links da tela. |
| [Segunda página](oportunidades-pagina.png) | A navegação preservou benefício, estado, município e ordenação. A validação automática também conferiu que um código de outra UF é recusado. |
| [Baixa concorrência no celular](oportunidades-baixa-celular.png) | O filtro veio do [Portal de Compras Públicas](https://www.portaldecompraspublicas.com.br/processos). A classificação pode coexistir com a indicação de exclusividade para ME no mesmo processo. |
| [Resultado vazio](oportunidades-vazio.png) | Uma busca sem correspondência manteve os critérios, removeu a opção de exportar e trouxe a mensagem para a área visível em 390 px. |

**Como conferir a origem.** Em Filtros especiais, selecione a classificação e combine objeto, número de processo, órgão, UF, município e ordenação. O link Conferir na fonte abre a mesma consulta. O portal determina as classificações e a paginação. Cada cartão aponta para a publicação original. A marcação ausente de um benefício fica como “Sem indicação” no CSV. As opções Próximos dias e Últimos 30 dias são recortes do próprio portal.

**Conferências e limites.** No [ensaio anterior](../editais-fontes-publicas/homologacao-conjunta.md#consultas-de-editais), a leitura das 27 listas públicas encontrou 5.570 entradas municipais no momento da verificação. Os resultados da busca podem mudar. O serviço valida os códigos, o filtro ativo, o número da página e a consistência das linhas antes de apresentar ou exportar os dados. As consultas de sessão e de oportunidades reutilizam a resposta válida por dois minutos. Mudanças na estrutura das páginas públicas podem exigir uma atualização da leitura. Uma resposta incompleta deve produzir um aviso de indisponibilidade.

**Correções da rodada de Editais.** O caminho do módulo no menu compartilhado foi corrigido após erro de compilação. A abertura inicial sem filtro devolvia 400 e passou a usar Exclusivo ME. O cliente HTTP se identifica como Tonni Core e solicita HTML, corrigindo as respostas 403 observadas nas consultas de processos. A repetição confirmou HTTP 200 nas seis classificações e na segunda página de Belo Horizonte. O teste do título de atas passou a conferir o texto decodificado do cabeçalho. A versão 10.0.16 de Microsoft.Bcl.Cryptography no utilitário de identidade corrigiu o [alerta NU1903](https://github.com/advisories/GHSA-jhxf-6qff-p2jg) da restauração.

## Documentos de transporte

Em **Logística → Documentos do transporte**, o administrador da filial com acesso a operações, clientes e finanças encontra os painéis, as listagens, os perfis de CT-e e MDF-e e as faixas de CT-e. Os cinco cadastros passaram por criação, consulta, edição e exclusão autenticadas. As sete imagens abaixo foram produzidas durante a ativação conjunta.

**Escopo do teste.** Os usuários registram os resultados recebidos de um emissor externo. A situação “Autorizado” indica o que o operador informou. A aplicação não assina nem transmite esses documentos à SEFAZ. Os testes usaram CNPJs, chaves e protocolos fictícios, sem validade fiscal.

| Cenário | Verificação |
|---|---|
| [Parâmetros do manifesto](mdfe-parametros.png) | Configurados emitente, ambiente, série, número anterior, RNTRC, tipo de transporte, transportador, modal e unidade de peso. A edição preservou o tipo ETC. |
| [CT-e e retorno informado](cte-autorizacao-informada.png) | A troca da UF de destino aplicou o CFOP de fora do estado e a volta a MG restaurou o estadual. A tela trouxe a placa da frota e o nome do motorista. R$ 55,20 de frete, R$ 5,30 de pedágio e R$ 1,15 de outros valores somaram R$ 61,65. Após a rejeição, o operador revisou o destino, conferiu e registrou o número 72. |
| [Painel de CT-e](cte-painel.png) | Por emitente, série e mês, a tela mostrou o documento registrado e um rascunho. A consulta em grade localizou a chave. O CSV de autorizados incluiu o valor da carga de R$ 380,15 e excluiu a cópia. |
| [Cartões no celular](cte-cartoes-celular.png) | Em 390 px, Editar e Excluir ficaram disponíveis no rascunho. A cópia preservou a chave da NF-e transportada e abriu sem autorização, protocolo ou número de CT-e. |
| [Encerramento no celular](mdfe-encerrado-celular.png) | O CT-e vinculado não pôde ser cancelado com o manifesto aberto. O operador registrou o encerramento do manifesto a 390 px. |
| [Painel de MDF-e](mdfe-painel.png) | O filtro de encerrados exibiu o único manifesto do perfil usado. O cancelamento externo do CT-e pôde então ser registrado. |
| [Faixa inutilizada](cte-inutilizacao.png) | O intervalo de 71 a 73 foi recusado por incluir o número 72, já usado e cancelado. A faixa de 73 a 79 recebeu o retorno de inutilização. A tentativa de usar o número 79 manteve o segundo documento em conferência. |

Os 12 testes de serviço incluíram duplicidade de número e reenvio da mesma operação, faixa sobreposta, alteração de parâmetros após a conferência, CT-e de outro ambiente, conflito de placa e documentos concorrentes. Na carga própria, o MDF-e usa chaves de NF-e. No frete para terceiros, usa CT-es autorizados pelo mesmo emitente no mesmo ambiente. Um teste gerou o romaneio, recusou uma placa incompatível, herdou o veículo e encontrou o CT-e no rastreio sem alterar o saldo de duas unidades. A primeira compilação dos testes encontrou uma ambiguidade no identificador da faixa. O teste passou a usar o nome qualificado da constante.

**Limites fiscais.** A prévia do modelo 57 e o manifesto do modelo 58 são registros internos. A verificação da composição da chave e de valores digitados não comprova autorização, enquadramento tributário ou validade do documento. O número anterior do perfil marca o início do controle local. A busca de NF-e importada consulta a filial, com alternativa de digitar uma chave. Os atalhos de disponibilidade abrem os portais de [CT-e](https://www.cte.fazenda.gov.br/portal/disponibilidade.aspx) e [MDF-e](https://dfe-portal.svrs.rs.gov.br/Mdfe/Disponibilidade). Não há consulta automática à autoridade, CT-e OS, geração de DACTE ou DAMDFE oficial, nem integração validada com um emissor.

## Notas em Advocacia e Contabilidade

No menu **Emissão e notas**, a equipe administrativa acessa a caixa fiscal, as notas e os perfis de emissão. O ensaio de navegador começou em Contabilidade e repetiu a jornada em Advocacia. Os três resultados do ensaio direcionado no Chrome foram comparados com os da execução conjunta. As notas deste ensaio são fictícias. **A situação Emitida representa um retorno informado pelo escritório.** A conferência da assinatura e o registro de um protocolo não constituem autorização fiscal.

| Etapa | Resultado verificado |
|---|---|
| [Configuração fiscal](notas-configuracao.png) | O perfil reuniu ambiente, modo, regime, CNPJ, município, dados de serviço e contatos. O navegador conferiu a ocultação e exibição da senha. O teste de aplicação leu uma chave temporária, recusou a senha incorreta e limpou os bytes do arquivo nos dois casos. |
| [NFS-e rápida a 390 px](notas-rapida-celular.png) | A empresa e o emitente foram trazidos da carteira. A pesquisa localizou o destinatário e o assistente indicou os quatro grupos preenchidos. O rascunho passou pela conferência, pelo registro de erro e pela revisão da descrição. |
| [Produtos e transporte](notas-produtos.png) | Duas unidades a R$ 40,00 cada, frete de R$ 5,00 e desconto de R$ 2,50 resultaram em R$ 82,50. Os testes de serviço rejeitaram uma divergência de um centavo e o lançamento de frete com a opção sem transporte. |
| [Caixa de Contabilidade](notas-painel-contabil.png) e [painel de Advocacia](notas-painel-juridico.png) | O filtro por mês, emitente e ambiente identificou a nota de R$ 157,50. O CSV trouxe referência, número e valor. Ao registrar o cancelamento, a nota saiu do total de emitidas e continuou no histórico de cancelamentos. |
| [Retorno a 390 px](notas-retorno-celular.png) | Conferidos o protocolo e o número, a versão foi protegida contra edição e exclusão. O rascunho de e-mail do destinatário foi separado do rascunho do contador. O fechamento do mês preparou outro rascunho com CSV. Nenhum e-mail foi transmitido. |

**Conferência de arquivos.** O ensaio assinou uma NF-e de teste de Minas Gerais e uma declaração de prestação de serviço (DPS). O Core rejeitou um código de produto divergente e uma discriminação diferente da prévia. O reenvio da mesma operação preservou a versão da nota e o resumo SHA-256. A primeira bateria de testes usou um esquema temporário com extensão inadequada. O resolvedor do Core o recusou. A correção manteve a restrição do resolvedor e usou um arquivo de teste com extensão `.xsd`. Os nove casos passaram após a correção.

**Limites.** Os esquemas de teste simplificados não substituem os esquemas oficiais. A prova local com certificado sintético não comprova titularidade, cadeia de confiança ou validade perante o órgão emissor. O teste não instala o certificado nem armazena a senha. O envio de mensagens é manual. A NFS-e e a NF-e podem receber conferência de XML de homologação quando a filial tem os recursos necessários no servidor. NFC-e e fatura permitem cadastro, revisão e retorno informado. Produção, transmissão a gateway, autorização e cancelamento pelo órgão fiscal não fizeram parte dos testes.

## Ondas de separação no Chrome

**Correção no ensaio do motorista.** Na rodada de documentos de transporte, a confirmação de gravação já estava visível e o teste tentou ler o campo de acesso antes de encontrá-lo na ficha. O Chrome interrompeu a sequência com `Cannot read properties of null (reading 'value')`. O teste passou a aguardar o carregamento completo da página e a presença do valor no campo. A repetição verificou a troca do acesso, o rastreador e o portal do destinatário. O verificador confere o registro inicial e os dois ensaios concluídos, sem gravar o valor do acesso no relatório.

Os pedidos de teste da seleção e do cancelamento usam a data fixa de 14/12/2026. O teste direcionado de ondas e a execução conjunta produziram os mesmos 14 resultados para a seleção, reserva, conferência, validade e cancelamento de pedidos. No Chrome, o ensaio conjunto registrou 18 confirmações de ondas, armazém, conferência de saída e entrega. As 11 capturas de ondas desta entrega vêm da execução conjunta. Ela repete as dez telas do ensaio direcionado e acrescenta a conferência independente com duas contas. A tabela agrupa os resultados por etapa. A execução conjunta confirmou o limite de seleção mesmo quando a busca oculta todos os pedidos marcados. O teste comparou a lista exibida com os dados que o formulário envia, conferindo a ordem, a numeração contínua dos campos e a ausência de pedidos duplicados após remoções e trocas. O navegador simulou a interrupção da rede na busca e na paginação. O MySQL local permaneceu em funcionamento.

| Cenário | Resultado verificado |
|---|---|
| Seleção entre buscas | A seleção do primeiro pedido sobreviveu à busca pelo segundo. Limpar os pedidos visíveis preservou o primeiro. A remoção pela lista de selecionados retirou o pedido oculto pelo filtro. |
| Respostas fora de ordem | A guia reteve a primeira resposta, que continha três pedidos, até que o navegador exibisse a nova consulta, com um pedido. Quando a resposta antiga chegou, a tela conservou o último filtro, as marcações e os dois pedidos selecionados. |
| [Interrupção da busca](onda-busca-interrompida.png) | Com a conexão interrompida apenas na guia de teste, a tela exibiu um aviso e retirou o resultado anterior. Os dois pedidos selecionados permaneceram na lista. Ao restabelecer a conexão, Enter repetiu a busca na mesma página sem enviar o formulário. |
| Seleção e edição | Dois pedidos permaneceram selecionados mesmo após uma busca sem resultado. A edição conservou a seleção e as instruções. |
| Reserva e endereço | A liberação agrupou dois pedidos no endereço A-01 e reservou quatro das nove unidades. |
| Reenvio da liberação | O reenvio do mesmo formulário manteve as quatro unidades reservadas, o saldo livre de cinco, a versão e o histórico. Uma operação nova com a versão antiga foi recusada com HTTP 409. |
| Disputa entre rascunhos | Dois rascunhos incluíam os mesmos pedidos. Quando o primeiro foi liberado, o segundo foi recusado. Os vínculos ficaram com a primeira onda, o terceiro pedido permaneceu livre e a exclusão do rascunho recusado preservou a operação original. |
| Divergência | O sistema rejeitou uma unidade conferida para duas esperadas sem justificativa. Com motivo, registrou a divergência e bloqueou a conclusão antecipada. A recontagem permitiu concluir os dois pedidos e manteve a única divergência no histórico. |
| Ficha final | Os dois pedidos passaram para separado. A ficha concluída manteve Editar e Excluir visíveis e desabilitados. As tabelas couberam na tela de 1.280 px. |
| Cancelamento no celular | A 390 px, o cancelamento devolveu o terceiro pedido à fila e reduziu a reserva de seis para quatro unidades. O saldo livre voltou a cinco. |
| Reenvio do cancelamento | Com o terceiro pedido já conferido em uma nova onda no celular, o reenvio do cancelamento anterior manteve seis unidades reservadas e três livres. Uma operação diferente com a versão antiga recebeu HTTP 409. As duas fichas e o pedido conservaram seu histórico. Ao cancelar a nova onda, o pedido voltou à fila sem a conferência antiga e as reservas voltaram a quatro. |
| Segunda página atrasada | O Chrome reteve a segunda página até uma busca específica exibir somente um pedido. A resposta atrasada não acrescentou linhas ao novo resultado. De volta à busca ampla, o teste conferiu a ordem e as 25 marcações. |
| [Interrupção da paginação](onda-paginacao-interrompida.png) | A segunda página falhou com a guia desconectada. O botão de carregar mais permaneceu disponível. Com a conexão restabelecida, a lista passou de 25 para 50 e depois para 51 pedidos distintos. Os 25 pedidos iniciais conservaram a ordem, a seleção e as marcações. |
| Limite e integridade do lote | Foram carregados 51 pedidos em páginas de 25, 25 e um. A tela impediu a seleção vazia e limitou o lote a 50. Ao substituir um pedido pelo que ficara de fora, o formulário preservou os outros 49 e desabilitou a inclusão de um 51º. Sem saldo para liberar a onda, o servidor preservou o rascunho, o saldo livre e a reserva anterior. |
| [Limite com filtro restrito](onda-limite-filtro.png) | Com os 50 pedidos selecionados fora da busca, a tela bloqueou tanto o único pedido visível quanto a seleção em lote. Ao remover um pedido oculto, o foco voltou à busca e uma vaga foi liberada. Incluir o pedido visível e reabrir as três páginas preservou os 50 identificadores e suas marcações. |
| [Pedido reagendado](onda-validade.png) | A liberação de uma onda para hoje considerou também a data do pedido. Com um lote válido por dez dias e uma saída reagendada para quinze dias à frente, a onda ficou em rascunho e os dois lotes permaneceram sem reserva. Após corrigir a data na ficha, a liberação passou. |
| Conferência independente | Em outra onda, duas contas separaram e conferiram sem exposição prévia das quantidades esperadas ao conferente. A leitura de duas unidades para três esperadas bloqueou a conclusão. A recontagem confirmou as três e o histórico preservou a divergência. |

[Seleção](onda-selecao.png) · [Onda concluída](onda-concluida.png) · [Onda com conferência independente](onda-conferencia-cega.png) · [Divergência mantida](onda-divergencia.png) · [Cancelamento no celular](onda-cancelada-celular.png) · [Pedido em nova onda no celular](onda-reserva-celular.png) · [Limite da seleção](onda-limite.png)

**Correção no teste de entrega.** A primeira repetição de armazém encontrou dois romaneios em rota porque procurava por “Romaneio” na filial inteira. O teste agora cria duas expedições, busca o nome único do pedido e verifica os identificadores do pedido e do lote. A primeira entrega baixou três das cinco unidades e liberou a reserva desse lote. O outro pedido permaneceu expedido, com cinco unidades físicas e uma reservada. O verificador compara a falha original com três repetições específicas e com a regressão completa.

## Motorista e rastreamento de entregas

**Correção confirmada no navegador.** Na rodada de motorista e rastreamento, depois de recusar um link antigo, a página do motorista mantinha a mensagem de acesso expirado ao receber o link válido na mesma aba. A página agora invalida a sessão anterior, descarta respostas antigas, lê o novo acesso e retira o código da barra de endereços. O teste marca o documento antes da troca e verifica se o mesmo documento abriu as entregas. Isso evita que uma recarga disfarce o problema. O registro da falha e o da repetição no ensaio direcionado integram a conferência de integridade.

**Atualização sem clique.** A condição do temporizador estava invertida. A atualização agora depende de uma sessão aberta com a página visível. No Chrome, o ensaio aguardou um ciclo real de 30 segundos em cada portal e conferiu a substituição dos cartões antes de qualquer intervenção manual. Uma permissão de notificação solicitada antes da troca de link também não é aplicada ao novo acesso.

| Conferência | Resultado observado |
|---|---|
| [Entregas do dia a 390 px](motorista-entregas-celular.png) | O motorista viu o romaneio atribuído a ele, atualizou os dados e encerrou a sessão. O link substituído e o revogado foram recusados. |
| [Configuração do GPS](motorista-gps.png) | O teste de conexão não alterou a posição. O servidor recusou a credencial de outro tipo, a placa divergente e uma latitude inválida. Aceitou duas posições simuladas, uma por placa e outra pelo identificador do veículo. |
| [Rotas ao vivo](motorista-rotas-ao-vivo.png) e [mapa no celular](motorista-mapa-celular.png) | A rota passou de sem posição para uma localização no mapa. A busca continuou aplicada após a atualização. O teste verificou pausa, retomada e zoom. |
| Entrega e estoque | Uma tentativa sem sucesso manteve a reserva de duas unidades. A entrega reagendada deixou três unidades físicas e nenhuma reservada. O veículo ficou em rota até o encerramento manual e voltou a ficar disponível. |
| [Acompanhamento e avaliação](motorista-avaliacao-celular.png) | O cliente viu os avisos de aproximação e de tentativa sem sucesso, sem o endereço da rota e o nome do motorista. A avaliação só foi habilitada após a entrega. A nota cinco ficou gravada e o acesso pôde ser revogado. |

Os nove testes específicos de aplicação também verificaram encerramento automático, reenvio de posição, atribuições incompatíveis, consentimento, interrupção da fila de avisos e geração semanal do resumo. As posições vieram de requisições HTTP locais com coordenadas fictícias. O mapa projeta os pontos sem calcular um trajeto por ruas. A estimativa depende da referência, da velocidade e dos tempos configurados. O portal publica os avisos da entrega. As notificações do motorista dependem da permissão e da página aberta. O compartilhamento do resumo pelo WhatsApp é manual. Não houve envio externo ou teste com rastreador físico.

## Fechamento de tarefas e conferência de docas

Duas operações válidas paravam com a mensagem “Selecione o registro vinculado”. O encerramento de tarefa do escritório e a conferência de doca em Logística chegavam à validação de uma mensagem contábil. O fluxo agora conclui a operação no próprio módulo. O comparativo preserva as duas falhas originais e a aprovação dos mesmos testes após a correção. O reenvio da mesma operação manteve uma versão e um histórico únicos. O sistema rejeitou uma segunda conclusão com uma nova operação.

## Automação do escritório e rotas

A equipe prepara propostas em um projeto. O administrador configura agente, instruções, fontes de consulta, contexto e modelo de tarefa ou minuta. Um fluxo pode utilizar um conjunto de chaves e valores e uma tabela com prioridade e prazo em dias corridos. A substituição das variáveis ocorre uma vez. Os anexos ficam disponíveis para consulta. Essa automação de tarefas e minutas não envia o conteúdo a serviços de IA.

| Cenário | O que o ensaio conferiu |
|---|---|
| [Modelo](juridico-modelo.png) e [revisão](juridico-revisao.png) | O modelo recuperou os dados do projeto e das fontes. Os testes recusaram chaves repetidas, variável desconhecida e regra ausente. Uma mudança nas fontes invalidou a aprovação da proposta anterior. |
| [Aprovação pelo celular](juridico-revisao-celular.png) e [tarefa](juridico-tarefa-celular.png) | A equipe comentou e ajustou a proposta. A confirmação criou uma única tarefa com o texto revisado. O histórico preservou a versão anterior. O reenvio manteve o vínculo original. |
| [Minuta aprovada](juridico-minuta.png) e [execuções](juridico-execucoes.png) | Uma rotina vencida avançou para a próxima data futura sem repetir ciclos atrasados. O download do TXT permaneceu bloqueado até a aprovação. A proposta recusada apareceu no filtro de recusas e não criou tarefa. |
| [Mapa e dois veículos](juridico-rotas.png) | Das quatro ordens abertas, três com coordenadas entraram na prévia uma única vez. A lista indicou a ordem sem localização. A busca combina título, cliente ou endereço com data opcional. |
| [Recálculo a 390 px](juridico-rota-celular.png) | A alteração de dois veículos para um manteve os três pontos. A troca para um dia sem ordens limpou a rota. Reaplicar um filtro de busca vazio preservou a lista de ordens. A versão e os campos da ordem consultada permaneceram iguais. |

O disparo das rotinas é manual. A equipe vê as próprias execuções e a administração revisa as decisões da unidade. Os testes também cobrem acesso a anexos entre filiais, isolamento de propostas e conflito de versão.

O cálculo local divide as paradas por setor e distribui a quantidade entre até dez veículos, com até 25 paradas por veículo. A distância estimada considera a linha reta entre os pontos e o retorno à base. A equipe precisa compatibilizar a sequência com os horários e o trajeto em vias públicas.

A opção Google Maps usa a chave de servidor `Tonni:Advocacia:GoogleMapsRoutesKey`. O administrador deve autorizar o envio das coordenadas da seleção atual. Os testes usaram um provedor simulado, verificaram os campos transmitidos, a nova ordem de visita, a distância e a duração e recusaram seleção desatualizada e resposta com índices repetidos. Não houve chamada real nem validação de custos. A integração segue a documentação de [cálculo de rotas](https://developers.google.com/maps/documentation/routes/reference/rest/v2/TopLevel/computeRoutes) e [ordenação de paradas](https://developers.google.com/maps/documentation/routes/opt-way).

## Avaliação de entrega

A [rodada anterior](../acesso-e-planos/homologacao-conjunta.md#correção-da-avaliação-de-entrega) identificou uma data fixa anterior à conclusão da entrega. O teste agora lê a data gravada pelo servidor. A execução atual confirmou a recusa do dia anterior e conferiu a data da entrega após a criação e a edição.

## Demonstração, acesso e planos

A página **Conhecer** abriu nos sete módulos a 1.460 e 390 px. Na tela de entrada, apenas Óticas e Contabilidade ofereceram a avaliação com cadastro. A navegação pública usa exemplos. As alterações de empresa foram feitas em bases fictícias.

| Percurso no Chrome | Resultado observado |
|---|---|
| [Tour de Logística](acesso-tour-logistica.png) | O avanço manual, a reprodução e a pausa funcionaram. Na demonstração da transportadora, a dica de abertura pôde ser dispensada. |
| [Exemplos de Óticas](acesso-tour-otica-celular.png) | A busca sem acento localizou Laboratório. Uma busca sem correspondência exibiu o aviso. O tour alternou o primeiro exemplo entre português e inglês. A tradução se limita ao tour. |
| [Prévia de sala](acesso-sala-celular.png) | O organizador gerou uma sala, um nome e um identificador de exemplo. Após limpar, outro preenchimento mostrou o participante com nome e identificador manuais, sem enviar o formulário. A prévia não inicia câmera ou reunião. |
| [Planos](acesso-planos-celular.png) | O plano escolhido chegou ao cadastro. O Chrome verificou também a abertura das dúvidas de Advocacia e o endereço do link institucional do PNCP em Editais. |
| [Cadastro](acesso-cadastro-celular.png) | As duas empresas foram criadas sem telefone. Em Contabilidade houve recusa de CNPJ inválido antes de aceitar os dados de teste. A validação dos dígitos não comprova titularidade. |
| [Confirmação](acesso-email-celular.png) | O reenvio gerou outro link. A aplicação retirou a confirmação da barra de endereços e pediu revisão antes de definir a senha. Senhas divergentes foram recusadas e o campo ficou vazio. |
| [Ativação](acesso-ativado-celular.png) | O novo acesso abriu a assinatura e o painel da respectiva empresa. O aceite estava no histórico. O teste conferiu a ausência do nome da empresa de demonstração no painel. |
| [Solicitação e histórico](acesso-pedido-celular.png) | A preferência por fatura foi salva. A exportação ficou pendente e sua retirada apareceu no histórico. A administração da matriz também abriu a assinatura em Logística e Advocacia. |
| [Projeção para onze clientes](acesso-previsao.png) | Na tabela fictícia do plano Completo, a segunda faixa aplicou R$ 20,00 aos onze clientes, totalizando R$ 220,00. O valor não representa preço comercial. |

A regressão inclui dez testes de avaliação e assinatura. Eles cobrem a validade de 24 horas do link, a recusa de reutilização depois da ativação, a separação entre empresas, o vencimento após 14 dias, as permissões, os cálculos e o reenvio de comandos. Uma tentativa inválida de encerramento ou de troca de plano não deixa mudanças para a operação seguinte na mesma sessão.

A criação pública de empresas fica desativada por padrão. O ensaio habilitou a opção em ambiente local, com mensagens gravadas em disco e valores simulados. O aceite não inclui envio externo, contratação, cobrança, exclusão de empresa ou execução automática de exportações. A tela registra solicitações e permite retirá-las. A prévia da sala é independente dos testes de mídia descritos adiante.

## Diário contábil e portal de XML

No Chrome, uma nota manual de R$ 12,50 e uma NF-e fictícia de R$ 40,00 geraram dois lançamentos. O total da seleção foi R$ 52,50. A revisão não gravou lançamentos. O teste voltou à seleção, conferiu as duas marcações e as duas contas e abriu a prévia novamente antes de confirmar. Ao estornar o lançamento de R$ 40,00, apenas a NF-e correspondente voltou a ficar disponível.

| Etapa | Resultado verificado |
|---|---|
| [Prontidão do cadastro](diario-prontidao.png) | A ficha preenchida apareceu com 100%. Cada grupo vale 20 pontos. Os grupos são CNPJ, inscrição municipal, endereço, regime tributário e situação e validade informadas do A1. |
| [Carteira fiscal](diario-carteira.png) | A empresa começou com uma nota pendente. A carteira indicou a regularização depois da contabilização e voltou a destacar a pendência após o estorno. |
| [Seleção no Diário](diario-lote.png) | A seleção respeitou a empresa e a competência. O envio repetido do mesmo XML foi recusado. O teste automatizado também bloqueou a inclusão manual da mesma chave de 44 dígitos na empresa. |
| [Revisão no celular](diario-previa-celular.png) | A prévia coube em 390 px. A volta preservou notas e contas. A confirmação exige um lote de até 100 notas e um par de contas para todo o lote. |
| [Lançamentos no celular](diario-resultado-celular.png) | As duas notas ficaram vinculadas a lançamentos distintos. A NF-e registrou R$ 40,00 em cada lado. A ficha do lançamento identificou a nota de origem. |
| [XMLs do contador](diario-portal-celular.png) | O portal recusou o e-mail divergente. Com a confirmação correta, o ZIP mensal incluiu o XML com a chave esperada. A revogação do convite bloqueou o acesso. |

A prévia expira em 15 minutos. A confirmação verifica o usuário, a empresa, a filial, os registros atuais, o período e a versão das contas. Os testes exercitaram o reenvio da operação, o fechamento do período, a alteração de dados entre revisão e confirmação, as diferenças de competência e o isolamento entre empresas.

O portal exige convite aceito e vigente para o contador, cliente ativo com o mesmo CNPJ e permissões de consulta e de acesso aos XMLs. O arquivo inclui apenas os XMLs originais importados daquela empresa, filial e competência. A montagem compara o SHA-256 de cada arquivo com o valor registrado na importação.

**Limites.** A carteira usa uma regra local. A pontuação começa em 100, perde 20 por obrigação vencida e cinco por nota pendente, com mínimo de zero. A falta de movimento exige atenção mesmo com 100 pontos. A prontidão avalia o cadastro informado. Não autentica o A1, nem atesta regularidade fiscal. Os exemplos de NF-e modelo 55, versão 4.00, foram assinados localmente com dados fictícios. A conferência do arquivo e da assinatura não substitui a validação da cadeia de confiança e a consulta à SEFAZ. O teste do Diário não efetuou emissão fiscal nem usou IA.

## E-mail próprio, propostas e operação da loja

O Chrome abriu a [recuperação de acesso de Óticas](oticas-recuperar-acesso.png) pelo login, informou um identificador fictício e conferiu a resposta neutra e o retorno à entrada. A página de origem do OpticHub havia retornado 404. Esta verificação cobre a solicitação no Core. Não houve entrega de link nem redefinição de senha.

| Cenário | Resultado verificado |
|---|---|
| [Domínio da filial](remetente-dns.png) | Em Advocacia e Óticas a falta do registro TXT manteve a configuração pendente, sem permitir o teste. Com a prova correta no resolvedor local, o teste gerou uma mensagem para o próprio remetente. |
| [Honorários](remetente-honorarios.png) | O atalho da ficha abriu a prévia para o endereço do cliente. O teste confirmou remetente, destinatário e R$ 120,00, sem as observações internas. |
| [Orçamento de Óticas a 390 px](remetente-oticas-celular.png) | Duas unidades de R$ 100,00, abatimento de R$ 20,00 e desconto de 10% produziram R$ 162,00. A prévia e a mensagem omitiram dados clínicos. O formulário exigiu confirmação antes do envio. |
| [Histórico de Óticas](remetente-historico-celular.png) | O ensaio localizou uma mensagem por destinatário esperado e conferiu o fim do processamento. Após desativar o remetente, a página ocultou a prova e o novo envio de teste. |
| [Fila Pix](pix-fila.png) | O formulário deixou a chave em branco após salvar. Duas execuções da régua mantiveram um lembrete para o mesmo saldo e a mesma configuração. |
| [Cobrança a 390 px](pix-codigo-celular.png) | O detalhe exibiu o QR e o código com chave fictícia e saldo de R$ 42,50. A decodificação local dos pixels do QR a 480 × 480 confirmou que o conteúdo coincide com o código Copia e Cola. A mensagem incluiu o mesmo código. O ensaio conferiu o destino do atalho de WhatsApp sem abri-lo. Marcar como tratado preservou o título. Desativar a régua impediu a reabertura do código pelo link. |
| [Menu por operador a 390 px](menu-operador-celular.png) | A loja ocultou Garantias. O operador herdou a escolha e ocultou Retornos também na visão geral. Restaurar o perfil individual preservou a escolha da loja. A restauração geral devolveu os dois atalhos. |

**Correção da varredura HTTP.** A primeira varredura classificou a tela de remetente como consulta de indicadores, apesar da resposta HTTP 200. O teste passou a exigir os formulários de configuração, seus campos e os comandos de gravação em quatro rotas. Foram verificadas as duas telas de remetente, a régua Pix e o menu da loja. Essas configurações ficam fora da contagem de 240 formulários de criação. As 25 consultas de Óticas mantiveram a conferência pela API.

**Correção no teste de envio.** Na rodada de remetente e loja, o arquivo de Óticas já existia enquanto a tela ainda indicava que a mensagem estava na fila. O teste agora consulta o histórico até o processamento terminar, com limite de tempo e sem repetir o envio. O ensaio compara o arquivo produzido pelo serviço de fila com a prévia aprovada.

Os cinco testes de remetente abrangem prova ausente, inválida ou antiga, indisponibilidade do resolvedor, isolamento por filial, permissões, reenvio, mudanças no cliente e validade da proposta. Os três testes da loja cobrem mudança de saldo, proteção e desativação da chave, herança e restrições por operador. A administração simultânea da filial e da matriz representa o proprietário para este fluxo. Essa equivalência precisa de aceite de negócio.

**Limites do ensaio.** A consulta TXT usou um resolvedor simulado no computador local. O serviço de fila gravou arquivos de teste em disco. A entrega por SMTP externo e a resolução pública continuam pendentes. A régua é manual, sem agendamento ou conciliação bancária. A desativação bloqueia a consulta no Core, mas um código Pix estático já copiado pode continuar em uso fora do sistema.

A [rodada de remetente e loja](../../homologacao-sete-modulos-2026-12-14/dominio-remetente/homologacao-conjunta.md) registrou a falta de capturas de NF-e ao retomar os testes com uma lista parcial de opções. Nesta rodada, o comando `node tests/expansao-proxy-local.mjs --conjunto` habilitou também as verificações de notas no Diário e no portal contábil. As capturas desta entrega são da execução conjunta.

## Recebimento por NF-e, etiquetas e rastreio

Em uma repetição anterior, o cadastro de produto retornou HTTP 400 porque o código do XML já tinha sido usado na tentativa anterior. A conferência na base fictícia local encontrou o mesmo código no cadastro, no lote e na conferência. A correção foi renovar as duas notas assinadas antes de repetir o navegador. A verificação de duplicidade da aplicação foi preservada. O utilitário [local-invoice-fixtures.ps1](../../../tests/local-invoice-fixtures.ps1) permite repetir a preparação sem apagar o estoque. A geração usa dois casos já incluídos na suíte .NET, sem aumentar o total de testes distintos.

As três rotinas de Logística usam telas próprias. O ensaio no Chrome complementa a contagem dos formulários genéricos da varredura HTTP. Todos os documentos do ensaio são fictícios.

| Etapa | Resultado verificado no Chrome |
|---|---|
| [Importar a NF-e](nfe-importar.png) | O responsável importou o XML assinado, baixou uma cópia idêntica, reprocessou a nota e encontrou o registro pela chave. A segunda importação na filial foi recusada. |
| [Vincular os itens](nfe-vinculos.png) | A tela sugeriu o produto pelo SKU. A conferência só abriu depois de corrigir os dados do palete. Até essa etapa, o saldo não mudou. |
| [Conferir a 390 px](nfe-contagem-celular.png) | O conferente registrou uma unidade sem ver a quantidade esperada. A tentativa de baixar o XML pelo perfil de conferência foi recusada. |
| [Aprovar a diferença](nfe-recebida.png) | A nota previa duas unidades e a contagem registrou uma. Após a aprovação com justificativa, a nota passou a recebida e o estoque ganhou uma unidade. |
| [Localizar o palete a 390 px](etiqueta-palete-celular.png) | O código digitado e a leitura simulada localizaram o mesmo palete. Parar a câmera encerrou a captura sintética. A entrada manual continuou disponível sem detector. |
| [Filtrar por CT-e](rastreio-documento.png) | O rastreio ligou dois documentos ao romaneio e mostrou a devolução. O CSV filtrado manteve o CT-e e excluiu a NF-e. |
| [Consultar os cartões a 390 px](rastreio-cartoes-celular.png) | A consulta abriu em tabela, grade e cartões. O teste acionou a pausa e a retomada da atualização automática. |

Os sete testes adicionais em .NET verificam a integridade do XML e a chave, o acesso por perfil e filial, as validações antes da entrada em estoque, a recusa e a reabertura, o conflito com lançamentos manuais, a busca exata por etiqueta e o filtro da exportação. O descarte é restrito à etapa anterior à movimentação. O XML marcado como homologação permite revisão sem movimentar o saldo. Para exercitar o fluxo de entrada, o teste assinou localmente um arquivo fictício com o indicador de produção.

Nos testes de rastreio em memória, o temporizador configurado para 30 segundos só recarregou a consulta em repouso. Pausa, guia oculta, foco nos filtros, alerta, texto selecionado ou edição pendente impediram a recarga. Os eventos simulados de permissão recusada ou tardia, leitura tardia, saída da página, guia oculta e código longo não enviaram o formulário. Esses casos integram os 17 testes JavaScript e estão fora da contagem dos 670 testes .NET. Para repetir os 13 testes de JavaScript em memória, execute `node --test tests/warehouse-trace.test.mjs` na raiz do projeto.

O limite do XML é de 500 KiB. A conferência aceita até 50 itens com quantidades inteiras positivas, produto e unidade correspondentes. Não há conversão automática. A assinatura e o resumo do XML são conferidos localmente. A validação da cadeia de confiança e a consulta à Sefaz ficam fora do ensaio. A captura por câmera depende do suporte do navegador. A validação de equipamentos físicos e de impressão continua pendente. O rastreio documental usa os eventos do romaneio. A posição do veículo fica no painel separado de [rotas ao vivo](#motorista-e-rastreamento-de-entregas).

## Portal contábil e operação do escritório

| Percurso | O que foi conferido |
|---|---|
| [Central do escritório](contabil-central.png) | A troca da empresa passou aos atalhos. A pesquisa do guia encontrou o procedimento selecionado. A consulta do cliente exibiu os dados autorizados da empresa vinculada. |
| [Catálogo](contabil-catalogo.png) | A cópia entrou em revisão na outra empresa e preservou a ficha original. O lançamento no Chrome usou R$ 130,50. O teste de integração também recusou uma segunda cópia conflitante. |
| [Seleção em tela de 390 px](contabil-encontro-celular.png) e [encontro efetivado](contabil-compensado.png) | A busca manteve os títulos da empresa. O encontro aplicou R$ 80,00 sobre um crédito de R$ 170,00 e uma obrigação de R$ 80,00. O crédito ficou em R$ 90,00. O estorno recompôs os dois títulos. O teste de integração verificou o lançamento vinculado e a conciliação do restante. |
| [Convite](contabil-convite.png), [portal a 390 px](contabil-portal-celular.png) e [resposta](contabil-resposta.png) | O destinatário aceitou o vínculo e enviou uma mensagem. O escritório respondeu e revogou o acesso. O teste impediu o acesso a informações de outra empresa. |
| Importação de carteira | A equipe revisou o CSV antes da inclusão, confirmou a empresa e cancelou o convite pendente. O teste de integração verificou a nova validação na confirmação e impediu o reenvio em duplicidade. |
| [Prévia da recuperação](contabil-recuperacao.png) | O navegador gerou uma cópia protegida, a equipe arquivou uma empresa e recuperou o mesmo cadastro. O teste de integração recusou um arquivo alterado e o uso em outra filial. |

Os seis testes adicionais do escritório fazem parte da contagem geral. Eles cobrem também a restrição de preferências ativas e a aplicação da data, das casas decimais e da paginação. A varredura HTTP exercitou os 25 cadastros editáveis de Contabilidade.

**Limites da operação.** O escritório compartilha o link manualmente. A mensageria é interna. O CSV atende a inclusão de até cem clientes novos por lote. O portal só expõe as informações previstas nas autorizações do vínculo. A operação local não envia e-mail ou WhatsApp, emite nota fiscal ou movimenta dinheiro no banco.

A cópia `.tonni` usa a proteção de dados da aplicação. Para recuperar um registro, preserve as chaves do ambiente. A recuperação individual exige a mesma empresa e filial, prévia válida e um cadastro compatível arquivado sem alteração posterior. O procedimento atende empresas, terceiros, itens do catálogo, centros e contas bancárias. A recuperação completa do banco segue o procedimento técnico próprio.

## Configuração de Óticas e demonstração

| Percurso | O que foi conferido |
|---|---|
| [Sua ótica](oticas-inicio.png) | O CEP recuperou o endereço de uma loja ativa da filial para o administrador. A edição manual da cidade prevaleceu sobre a sugestão. A ficha oficial manteve a cidade original. |
| [Preferências](oticas-preferencias.png) | Avançar e voltar preservou o nome e a prioridade. A edição restaurou os indicadores e o menu. A exclusão retirou as preferências. Pular a segunda etapa descartou a opção de ocultar o estoque. |
| [Painel a 390 px](oticas-inicio-celular.png) | A prioridade de estoque trouxe o atalho correspondente para o início. A equipe sem acesso clínico continuou sem atalho de exames. O agrupamento por vendedor está disponível a partir das vendas dos últimos sete dias. |
| [Demonstração](oticas-exemplo.png) | A página exibiu seis exemplos fictícios. O filtro de estoque deixou apenas dois. Os indicadores e totais da loja permaneceram iguais depois da consulta. |

Quatro testes adicionais verificaram a separação por usuário na filial, o retorno ao padrão após a exclusão, os campos de contato e endereço, o bloqueio de um segundo perfil e a recusa de escrita na demonstração. A sugestão de CEP usa até cem cadastros locais recentes disponíveis ao administrador e omite endereços divergentes. Não há busca externa de CEP. Os exemplos cobrem balcão, estoque e agenda em modo de leitura.

## Portal do depositante e administração de Logística

O teste partiu dos dois lotes usados na separação por validade. Após cancelar a onda, o armazém voltou a ter seis unidades livres. Em seguida, uma sessão do Chrome sem os cookies administrativos abriu o acesso do cliente.

| Evidência | Verificação |
|---|---|
| [Estoque do cliente](depositante-estoque.png) | O cliente viu apenas seus dois lotes. As 40 unidades da outra loja ficaram fora da consulta. O CSV filtrado trouxe o lote A e omitiu o B. O acesso sem permissão financeira não exibiu a aba de faturamento. |
| [Solicitação em tela estreita](depositante-pedido-celular.png) | Em 390 × 844, o formulário mostrou o texto completo do lote escolhido e o saldo livre de três unidades. A solicitação de uma unidade seguiu para análise. |
| [Aprovação e vínculo com o pedido](depositante-aprovacao.png) | A aprovação abriu o caminho para o pedido em espera de separação no lote correto. A solicitação enviada por planilha foi recusada com motivo. |
| [Histórico de alterações](logistica-auditoria.png) | A inscrição municipal passou de 12300 para 12345. O histórico registrou os dois valores. A mudança do e-mail apareceu com os dados protegidos na tela e no CSV. |
| [Arquivo no celular](logistica-arquivos-celular.png) | A busca encontrou o anexo do recebimento, a ficha de origem, o tipo e o tamanho. A leitura do arquivo retornou o conteúdo enviado e o CSV incluiu seu nome. |
| [Guia do armazém](guia-armazem.png) | O índice listou 25 capítulos. A pesquisa localizou o portal e a navegação avançou até o glossário e voltou ao capítulo do cliente. |

A importação aceita até 50 linhas e 96 KB em CSV. No ensaio, uma segunda linha de outro depositante invalidou todo o arquivo. A correção seguida de dois envios produziu uma única solicitação. A aprovação conferiu o estoque novamente. Em teste de integração, a separação de quatro unidades deixou duas livres e impediu a aprovação seguinte de quatro. Trocar o lote do pedido aprovado e transferir a titularidade do recebimento por edição também foram recusados.

O acesso por link vale até a data configurada. Quem recebe o link possui as permissões daquela consulta, portanto o armazém deve controlar sua distribuição. A edição ou substituição invalida o anterior. Depois da desativação, o novo link também foi recusado. A consulta comum da ficha pela API omitiu a chave. Os testes de integração verificaram os limites por cliente e filial e a permissão para consultar preços, serviços e faturas.

As preferências de frota ajustam a unidade de combustível, a média de consumo e a antecedência dos lembretes por filial. O cadastro fiscal valida formatos localmente. A listagem de anexos considera registros ativos. O detalhamento das alterações começa nos eventos gravados com esse recurso. Os capítulos sobre quarentena e NF-e explicam limites e procedimentos, sem comprovar integrações externas.

## Operação e administração de Recarga

A [rodada anterior](../../homologacao-sete-modulos-2026-12-14/escritorio-juridico/homologacao-conjunta.md) cobria 20 rotinas de Recarga. A rede passou a ter 30. Os sete cadastros novos têm criação, consulta, edição e exclusão de registros elegíveis. O painel de configuração e os dois guias complementam os cadastros. Os cenários abaixo foram executados no Chrome com dados fictícios.

| Fluxo | Evidência e resultado |
|---|---|
| Inventário de equipamentos | As telas de estações e de conectores ofereceram a exportação por nome. Para cada uma, a consulta com o nome cadastrado incluiu o ID e o nome no CSV. A busca sem correspondência conservou o cabeçalho e omitiu o ID. |
| [Comunicados](rede-comunicados.png) | A publicação usou o item ativo P1 do dicionário exportado em CSV. A leitura foi confirmada uma vez. A abertura do detalhe preservou o idioma e a retirada do comunicado o removeu da busca por publicados. O contador representa confirmações manuais. |
| [Atendimento no celular](rede-atendimento-celular.png) | Após uma primeira resposta, o atendimento foi reaberto e recebeu nova resposta. A ficha preservou a anterior, o protocolo e o motivo da reabertura. A página coube em 390 px de largura. |
| Publicação de versão | A versão Web 1.0.1 passou de rascunho para vigente e recebeu data de publicação. O serviço exige a retirada da versão anterior do mesmo aplicativo e plataforma na filial. Não houve envio de instaladores. |
| [Guia OCPP](rede-guia-ocpp.png) e [guia de operação no celular](rede-guia-celular.png) | Um atalho do perfil de administração levou ao guia técnico. Ocultar a opção retirou o link do menu e preservou a autorização para abrir a página. Após excluir a personalização, a navegação voltou ao padrão. |
| [Parâmetros](rede-parametros.png) e [pré-pagamento no celular](rede-pagamento-celular.png) | A escolha de R$ 15,00 abriu o crédito com canal e valor preenchidos. O saldo inicial de R$ 30,00 subiu para R$ 45,00 após a confirmação com comprovante de teste. |
| [Painel de operação](rede-monitoramento.png) e [queda de conexão no celular](rede-interrupcao-celular.png) | Com a guia desconectada, o painel em modo escuro avisou da falha e manteve os dados do conector. A retomada da atualização preservou a estação filtrada e o alerta de estado. O teste também conferiu a pausa e a volta ao modo claro. O intervalo programado é de 30 segundos. |
| [Carga manual](rede-carga-manual.png) e [extrato](rede-carteira.png) | O e-mail identificou o motorista. O preço de R$ 2,20 por kWh mais R$ 0,10 de adicional resultou em R$ 11,50 para 5 kWh. O encerramento repetido pelo simulador gerou um débito, com saldo de R$ 33,50. Estornar a cobrança e reverter o crédito restaurou os R$ 30,00 iniciais. |

### Critérios de cobrança verificados

O grupo focado de Recarga e OCPP executou 15 testes. Quatro casos fixaram o preço no início da solicitação, arquivaram a configuração e enviaram duas vezes o encerramento. Com preço de R$ 2,20 por kWh e 5 kWh medidos, os resultados foram os seguintes.

| Forma de cobrança | Saldo inicial | Resultado | Saldo final antes de eventual estorno |
|---|---:|---|---:|
| E-mail da carteira com saldo suficiente | R$ 20,00 | Paga | R$ 9,00 |
| E-mail da carteira sem autorização para saldo negativo | R$ 2,00 | Aguardando pagamento | R$ 2,00 |
| E-mail da carteira com autorização para saldo negativo | R$ 2,00 | Paga | −R$ 9,00 |
| Dinheiro recebido fora do sistema | R$ 2,00 | Sem cobrança interna | R$ 2,00 |

O adicional é um valor operacional configurável. O fator de 0,25 kg de CO₂ por kWh resultou em 1,25 kg de referência. A medição veio de um simulador OCPP 1.6 JSON em rede local. O ensaio não comprova benefícios ambientais, cálculo fiscal, acionamento remoto, compatibilidade com equipamentos físicos, liquidação bancária ou integração com provedores de pagamento. O cadastro dos canais usa identificadores e referências de cofre. Nenhuma chave privada é necessária no formulário.

## Escritório de Advocacia

Advocacia passou de 54 para 57 rotinas e de 275 para 310 controles de cadastro. Todos os 38 cadastros editáveis passaram pelo ciclo de criação, leitura, edição e arquivamento via HTTP. Os testes de navegador percorreram as etapas abaixo com dados fictícios.

| Etapa | Verificação |
|---|---|
| [Carteira de clientes](juridico-carteira.png) | O cliente passou à etapa Contrato e à situação Em espera, com retorno e responsável. As duas condições funcionaram juntas. O CSV omitiu o relato e a consulta administrativa exibiu apenas o relato escolhido após confirmação. |
| [Projetos e resumo semanal](juridico-semana.png) | O teste registrou instruções e lembrete, respondeu à conversa do projeto, marcou a conversa como concluída e encontrou a tarefa e o projeto na semana selecionada. |
| [Aprovações](juridico-aprovacoes.png) | A busca identificou a inscrição por número e UF. A fila reuniu o aviso e o monitoramento. O aviso recusado voltou à edição, seguiu para nova análise e foi publicado. |
| [Caixa de entrada a 390 px](juridico-entrada-celular.png) | A aba de urgências apresentou o aviso e a tarefa. O teste conferiu os identificadores das duas fichas de origem. |
| [Acompanhamento](juridico-acompanhamento.png) | O monitoramento aprovado relacionou uma publicação ao advogado. A pausa retirou a correspondência da consulta. O teste retomou o monitoramento e verificou a visão geral. |
| [Fechamento](juridico-fechamento.png) | A conta começou com R$ 120,00 e recebeu R$ 75,00. A divergência impediu o fechamento. A revisão do extrato permitiu confirmar o saldo de R$ 195,00. O teste leu as três abas do Excel, verificou a classificação e o valor numérico, reabriu o mês, arquivou o rascunho e estornou a entrada. |
| [Saldos no celular](juridico-contas-celular.png) | A 390 px, cada conta mostra saldo inicial, entradas, saídas e saldo final sem rolagem lateral. |
| Preferência por perfil | Ocultar o atalho do calendário na administração preservou o acesso autorizado pela rota. Desativar a preferência recuperou o atalho. |

**Correções durante a conferência.** O teste da OAB procurava um endereço sem o filtro de retorno. A verificação passou a comparar o caminho da ficha, mantendo a pesquisa do usuário. A identificação da filial no resumo semanal ganhou a mesma cor clara do título. A tabela de saldos exigia deslocamento lateral no celular. O novo formato agrupa os valores por conta e o teste mede a largura e confere o saldo de R$ 195,00.

**Regras para aceite.** A carteira diferencia estágio comercial e situação do cliente. O resumo semanal vai de segunda a domingo. A administração decide sobre avisos e monitoramentos. A configuração específica do perfil tem precedência sobre a geral. O cadastro de colaborador não concede acesso de login. Na consulta de dados sensíveis a confirmação vale para um relato. As fichas de origem continuam sujeitas às permissões do Core.

O fechamento confere o saldo total informado manualmente contra a soma de todas as contas e do caixa geral. A primeira regra compatível com a descrição classifica o movimento. Uma mudança após a prévia exige nova conferência. Fechar um mês bloqueia movimentos que afetem aquele saldo, inclusive os anteriores. A reabertura exige justificativa e começa pelo mês mais recente. Os testes .NET também verificaram a ordem de reabertura, os estornos, os vínculos e as restrições entre perfis.

**Limites.** Os avisos, as conversas e as publicações são internos. O ensaio não acessou tribunais, registros oficiais da OAB, bancos ou serviços de mensageria. A exportação é um arquivo gerencial, sem envio ao contador ou transmissão fiscal. A tela de relatos não implanta senha adicional.

## Ordens de oficina e de transporte

O Chrome e os testes de integração cobriram o fluxo abaixo. Os novos registros ficam em **Logística → Oficina e serviços**. O painel usa o período da entrada nas ordens e o período da última alteração nos serviços.

| Etapa | O que foi conferido |
|---|---|
| [Catálogo e promoção](ordem-catalogo.png) | A rota reutilizou local e motivo ativos. Na consulta de serviços por código, a promoção válida no dia reduziu a hora de R$ 90,00 para R$ 75,00. A ocultação do indicador funcionou no navegador. |
| [Prévia e gravação](ordem-composicao.png) | Uma hora e meia de serviço custou R$ 112,50. O desconto da linha reduziu esse valor a R$ 110,00. Duas peças somaram R$ 20,00. O acréscimo de R$ 2,00 e o desconto geral de R$ 7,00 levaram o total a **R$ 125,00**. A prévia, o registro salvo e a fatura coincidiram. O custo de R$ 56,00 e a comissão estimada de R$ 12,50 deixaram R$ 56,50 de resultado previsto. |
| [Execução](ordem-oficina.png) | A ficha preservou o checklist. A aprovação permitiu iniciar o trabalho e o veículo ficou na oficina, inclusive durante a espera por peças. A conclusão liberou o veículo. Os testes de integração recusaram nova ocupação do mesmo box ou veículo e verificaram a liberação por cancelamento. |
| [Cobrança e reversão](ordem-fatura.png) | A entrega disponibilizou a ordem para a fatura do mês. A emissão criou o vínculo e impediu duplicação. O cancelamento removeu o vínculo e restaurou a situação Entregue. O indicador A faturar voltou a incluir o valor. Ordens à vista ou sem cobrança ficaram fora da fatura. |
| [Transporte](ordem-transporte.png) | A viagem preencheu o percurso Contagem → Uberaba. O navegador registrou recusa, reabertura e cancelamento. Em outro teste, a conclusão ficou bloqueada até o registro do retorno da viagem. |
| [Painel no celular](ordem-painel-celular.png) | A busca por período encontrou as duas ordens na tabela e no Kanban de 390 px. A exportação filtrada trouxe somente a oficina. A pesquisa por serviço ignorou acentos, o período invertido foi recusado e o perfil sem permissão não obteve acesso ao painel. |

**Correções verificadas.** O mecanismo Razor confundia a expressão do título com uma diretiva. A expressão explícita permitiu compilar o formulário. Ao vincular um veículo, a tela desativa a placa avulsa e o servidor usa a placa da frota. A aprovação exige rever o orçamento se o serviço mudar. O preço aprovado é preservado nas etapas seguintes.

**Limites do ensaio.** A comissão é uma previsão. O lançamento de peças registra custo e valor sem baixa automática no estoque. A fatura é interna e não emite documento fiscal nem movimenta uma conta bancária. O endereço do cadastro não faz consulta de geolocalização. A equipe ainda precisa validar os critérios comerciais e os vínculos com os sistemas externos.

## Horários, fila e acompanhamento em Óticas

| Etapa | Resultado verificado |
|---|---|
| [Horários do dia](oticas-horarios.png) | O horário selecionado preencheu profissional, data, hora e duração. Tentar reservá-lo de novo foi recusado e o horário ocupado saiu da lista. Os testes de integração cobriram sobreposição parcial, cliente em outro profissional, horários contíguos, bloqueio, cancelamento e liberação da vaga. |
| [Balcão no celular](oticas-fila-celular.png) | Registrar a chegada vinculou a ficha da fila ao agendamento. O início com o PIN do profissional e a conclusão atualizaram as duas fichas. Os testes de integração cobriram PIN incorreto, preservação ao editar, profissional ocupado, desistência e motivo de perda. |
| [Acompanhamento e QR](oticas-acompanhamento.png) | A ordem preencheu o cliente e a previsão. A leitura dos pixels do QR renderizado pelo Chrome, a 480 × 480 px, reproduziu o endereço individual. A comparação usou o SHA-256 do endereço. |
| [Em laboratório](oticas-pedido-celular.png) | Na tela de 390 px, sem sessão, o cliente viu a etapa e o recado. A consulta omitiu dados internos, o primeiro nome e o saldo. Os acessos incrementaram o contador sem invalidar uma edição em curso. |
| [Acesso substituído](oticas-link-revogado.png) e [retirada](oticas-retirada-celular.png) | Após a conferência, a substituição do QR invalidou o acesso antigo. Na mesma guia, o novo endereço mostrou a retirada e o primeiro nome autorizado. A desativação rejeitou novas consultas sem aumentar o contador. |

### Verificação da consulta pública

Em uma rodada anterior, a verificação de privacidade interrompeu o ensaio porque os dígitos do custo fictício (188) também apareciam no código público aleatório de dez caracteres. A conferência na base de testes confirmou a coincidência e a opção de exibir saldo estava desmarcada. O teste passou a validar o título público inteiro contra o código da ficha e a retirar somente essa ocorrência da verificação de texto privado. A primeira versão da comparação esperava a palavra “Pedido” e foi interrompida pelo título “PEDIDO” exibido pelo Chrome. A verificação corrigida aceita as duas apresentações do rótulo e exige o código exato em ambas. Também exige que o elemento de saldo esteja ausente quando a publicação está desabilitada.

Quatro testes JavaScript cobrem a coincidência legítima, a reprodução de informação interna em outro trecho da página, um código divergente e a consulta revogada. As 189 capturas desta entrega correspondem ao ensaio conjunto de 15 de dezembro.

### Regras adotadas para Óticas

A disponibilidade usa a hora local do servidor. O intervalo inicial é das 8h às 18h em blocos de 30 minutos, com filtros ajustáveis. Uma marcação ocupa a agenda do profissional e do cliente informado. Cancelamento ou não comparecimento liberam a vaga. O balcão aceita entradas avulsas. O registro de chegada de uma reserva exige o dia agendado e um profissional. A fila lista por chegada e permite ao operador escolher a próxima ficha. Cada profissional atende uma pessoa por vez.

O link individual permite consulta a quem o receber. A validade sugerida é de 30 dias e o limite é de 365 dias. A etapa pode ser manual ou acompanhar a ordem. Nome e saldo dependem de autorização na ficha. O saldo publicado é informado pelo operador. A conferência do compartilhamento limitou-se à preparação do texto e do endereço, sem mensagens enviadas. A leitura do QR foi digital, sem câmera externa nem impressora física.

### Correções no navegador

A troca de link na mesma guia alterava apenas o fragmento da URL e mantinha o aviso anterior. A tela agora refaz a consulta. O teste de impressão também passou a devolver o controle do modo de mídia ao Chrome antes de gerar os comprovantes A4 e de 80 mm.

## Equipe, comissões e acertos

A ação na fatura abre a comissão da parcela escolhida. A referência do Pix e o valor da parcela chegaram ao formulário. A partir do painel filtrado, a ação de preparar o acerto preservou a pessoa e o início do período. No celular, cada valor do acerto e do extrato aparece junto ao seu rótulo. O ensaio mediu a largura das tabelas a 390 px. Durante a revisão visual, o acerto pago ainda indicava “A pagar”. A correção atualiza o movimento da ficha, e o teste confere a sequência “A pagar”, “Pago ao colaborador” e “Baixa estornada”.

| Fluxo | O que foi conferido |
|---|---|
| [Avaliação da equipe](equipe-qualidade.png) | A nota 9 de um colaborador produziu média 9 e NPS 100 com uma única avaliação. A comparação entre períodos também tem teste de integração. |
| [Comissão](equipe-comissao.png) | Uma regra de 10% sobre o recebimento parcial de R$ 120,00 produziu R$ 12,00. A tentativa de estornar a parcela após a aprovação foi bloqueada e os R$ 120,00 continuaram recebidos. |
| [Painel](equipe-painel.png) | A consulta por colaborador, tipo, origem e situação retornou a mesma comissão na página, na API e no CSV. O Excel manteve 120 e 12 como números. |
| [Fechamento](equipe-fechamento.png) | O acerto reuniu a comissão aprovada e um vale liberado de R$ 5,00. O saldo ficou em R$ 7,00. A integração também recusou prévia desatualizada e sobreposição de períodos. |
| [Baixa no celular](equipe-baixa-celular.png) e [extrato](equipe-extrato-celular.png) | A baixa de R$ 7,00 marcou a comissão como paga e o vale como acertado. O estorno reabriu o vale e marcou a comissão como estornada. O vale pôde então ser estornado. |
| [Pagamento ao parceiro](equipe-parceiro.png) | O pagamento de R$ 75,00 à transportadora parceira foi registrado e revertido. A suíte conferiu a recusa de comprovante já utilizado. |

### Critérios adotados para validação

O cálculo usa valor fixo ou percentual com arredondamento de meio centavo para longe de zero. Uma comissão do mesmo tipo, pessoa e fatura não pode remunerar simultaneamente a emissão e as respectivas parcelas. O fechamento reúne as comissões aprovadas e os vales liberados no intervalo. Pendências e alterações após a prévia exigem revisão.

O vale entra no custo quando é liberado. A baixa do acerto registra apenas a diferença. Três testes de integração confirmaram os cenários de pagamento, devolução e compensação integral. O reenvio da mesma baixa não duplicou a despesa. Os registros são internos, sem transferência bancária ou processamento de folha. Os filtros de pessoa omitem pagamentos de transportadoras.

### Ajustes no ensaio

A [rodada de equipe e comissões](../../homologacao-sete-modulos-2026-12-14/equipe-e-comissoes/homologacao-conjunta.md) registrou atrasos na abertura do Chrome e falhas de conexão no ambiente de teste. Nesta execução, o grupo de 14 testes de armazém e Logística passou três vezes, assim como o grupo de nove testes de salas. Quatro testes dos produtos anteriores foram repetidos separadamente e na suíte completa. O isolamento das conexões aplica-se ao processo de testes. As verificações focadas e suas repetições ficam fora da contagem da regressão.

## Rotas, fretes e armazenagem

A regressão conferiu novamente a troca entre tabela e tarifa avulsa e a distinção entre o subtotal filtrado e o valor integral da fatura.

| Cenário | Resultado verificado |
|---|---|
| Programação | O modelo de Contagem a Uberaba conservou a parada em Betim. A viagem das 22h30 às 4h terminou no dia seguinte. Uma segunda reserva no mesmo intervalo foi recusada. |
| Troca de tarifa | O campo de preço avulso voltou a aceitar edição ao retirar a tabela e foi desabilitado ao selecioná-la novamente. A prévia e o registro usaram a mesma regra de cálculo. |
| Cotação | A carga de 10 kg e 0,2 m³ passou a 60 kg cobráveis pelo fator de 300 kg/m³. A base de R$ 10,00, os 100 km a R$ 2,00, o peso a R$ 0,50 e o seguro de 1% sobre R$ 1.000,00 somaram R$ 250,00. |
| Armazenagem | Seis diárias, com duas de franquia e tarifa de R$ 12,50, resultaram em R$ 50,00. O mínimo de R$ 10,00 não alterou esse valor. |
| Conciliação | A busca pelo frete e o CSV mostraram apenas o lançamento de R$ 250,00. A linha de faturamento e a prévia incluíram os dois serviços aprovados e mostraram R$ 300,00. |
| Baixa e reversão | A 390 px, a baixa de R$ 120,00 deixou R$ 180,00. O painel por cliente preservou os valores. Após a quitação, dois estornos devolveram a fatura à situação em aberto. O cancelamento liberou os dois serviços sem vínculo de cobrança. |
| Estoque e entrega | No Chrome, cinco unidades a R$ 40,00 apareceram como R$ 200,00 no painel do depositante. Em um teste separado de integração, a entrega de uma das cinco unidades deixou R$ 160,00, um palete em uso e um lote. A entrega apareceu no prazo com nota 9. O perfil sem acesso financeiro não recebeu a coluna de valores. |

[Modelo aplicado](transporte-rota.png) · [Prévia da cotação](transporte-cotacao.png) · [Conciliação com filtro](transporte-conciliacao.png) · [Fatura no celular](transporte-fatura-celular.png) · [Painel](transporte-painel.png) · [Painel no celular](transporte-painel-celular.png)

### Regras para validação de negócio

O frete usa o maior entre peso real e peso cubado. A soma da base, quilometragem, peso e seguro respeita o mínimo da tabela. A armazenagem aplica franquia e mínimo a cada lançamento. A quantidade é informada pela equipe. A cobrança é interna, sem emissão fiscal, pagamento bancário ou envio ao cliente. A fatura reúne os serviços aprovados e as ordens entregues com condição de fatura mensal do cliente na competência. Alterar a composição depois da prévia exige rever o rascunho.

O percentual de ocupação por depositante usa os endereços ativos cadastrados. Uma posição compartilhada pode contar para mais de um cliente. Os lotes sem custo são indicados à parte. A satisfação e o prazo usam apenas as entregas com nota e previsão, respectivamente. Os custos por km consideram as viagens concluídas e as despesas atribuídas a cada veículo no mês.

## Devoluções, trocas e cancelamentos em Óticas

Na ficha de uma venda confirmada, **Devolver ou trocar** abre a seleção por linha. O operador informa quantidade e motivo e escolhe entre estorno e crédito. **Cancelar venda** desfaz a operação integral. A cópia cria um rascunho sem reutilizar os pagamentos ou o vínculo com a ordem de serviço.

| Cenário | Resultado verificado |
|---|---|
| Repetição de produto | O Chrome selecionou duas linhas da mesma armação com preços diferentes. O estorno de R$ 140,00 deixou R$ 79,99 na venda. A ficha manteve a linha disponível e o relatório refletiu a devolução. |
| Troca no celular | A 390 px, o último item gerou R$ 79,99 de crédito para o cliente da venda. O saldo físico voltou a três unidades. Inutilizar o crédito intacto preservou o estoque. |
| Cancelamento | A venda de R$ 90,00 gerou saída de R$ 75,00 e restituição de R$ 15,00 ao crédito original. O saldo de estoque e o painel voltaram aos valores anteriores. A cópia permaneceu em rascunho. |
| Crédito | No MySQL, uma troca de R$ 100,00 financiou R$ 20,00 de uma segunda venda. A inutilização foi bloqueada com saldo de R$ 80,00. O cancelamento dessa venda recompôs o saldo e conservou o uso e a restituição no histórico. |
| Filtros | A lista e a API aplicaram a empresa e a filial da sessão, busca, situação e período. O filtro de utilização considera os débitos originais. Datas inválidas e intervalos invertidos foram recusados. O teste separou vencidos de disponíveis e isolou rascunhos apagados. |
| Comprovante | O Chrome gerou PDFs em memória. O teste leu as larguras A4 e 80 mm, reabriu a ficha e conferiu o formato salvo e os valores. Impressora física e emissão fiscal ficam fora do ensaio. |
| Regras de negócio | O teste conferiu o último centavo após rateios, a ausência de movimento de estoque para serviços, a reserva da ordem novamente pronta, os bloqueios por parcelas já movimentadas e o cashback gerado já gasto. Um motivo curto com documento fiscal vinculado manteve o estoque original. |

[Comprovante](oticas-comprovante.png) · [Estorno](oticas-estorno.png) · [Seleção de itens](oticas-itens-devolucao.png) · [Devolução parcial](oticas-devolucao-parcial.png) · [Troca no celular](oticas-troca-celular.png) · [Crédito no celular](oticas-credito-celular.png) · [Filtros](oticas-trocas-filtro.png)

**Condições para o aceite funcional.** O estorno parcial é local e exige venda sem crédito aplicado nem crediário. O crediário permite cancelamento integral com parcelas intactas ou troca após quitação. O crédito de troca sem prazo informado vale 90 dias. A inutilização exige saldo intacto. O cancelamento exige motivo com pelo menos 15 caracteres quando há documento fiscal vinculado e bloqueia situações fiscais em aberto que precisam de regularização. Os testes não enviaram cancelamentos a órgãos fiscais ou provedores financeiros. Vendas antigas sem o registro dos itens confirmados exigem análise antes de reverter o estoque.

## Videoconferência em duas sessões do Chrome

A organização e um ouvinte entraram com perfis isolados. A segunda sessão usou tela de 390 px. O teste fez uma chamada pelo LiveKit local com áudio e câmera sintéticos e conferiu o que apareceu para cada pessoa.

| Cenário | Resultado verificado |
|---|---|
| [Dispositivos antes da reunião](sala-dispositivos.png) | A câmera exibiu a imagem sintética. Ao salvar, o navegador encerrou a prévia. A entrada pelo código em letras minúsculas e pelo link local abriu o pedido de senha. Um endereço de outro ambiente foi recusado. |
| Pessoas e reações | A admissão exigiu o convite e a senha configurada. A organização viu a mão levantada e a reação, abaixou a mão do ouvinte e realizou o sorteio entre os admitidos. |
| [Quadro compartilhado](sala-quadro.png) | As duas pessoas desenharam no mesmo quadro. O teste verificou os pixels da outra pessoa antes do comando de desfazer. A atualização das notas foi conferida em duas versões. |
| [Enquete no celular](sala-enquete-celular.png) | A organização abriu uma pergunta com duas opções, recebeu o voto do ouvinte e encerrou a votação. O encerramento chegou ao celular. |
| [Apresentação](sala-video.png) | O cronômetro e o endereço HTTPS chegaram ao convidado. A página externa não foi aberta. O teste gerou um vídeo WebM na memória, enviou o arquivo, confirmou a reprodução no outro navegador, verificou a pausa antes do término do vídeo, a retomada e a retirada. |
| [Bloqueios da reunião](sala-bloqueios.png) | Os controles do quadro e das notas foram bloqueados para o convidado. A mudança de permissão do microfone manteve o acesso da organização. A concessão de áudio, vídeo e tela ao participante foi conferida nos testes de integração. |
| [Grupos simultâneos](sala-grupos.png) | O convidado recebeu cópias do quadro e das notas em outro canal. Uma mensagem do grupo só apareceu para a organização depois de entrar nele. Ao reunir todos, os dois voltaram ao mesmo canal e à conversa principal sem a mensagem do grupo. |
| Encerramento | O convite passou a responder HTTP 404. O processamento em segundo plano desconectou as duas sessões. A conversa deixou de aparecer para o convidado e o histórico da sala principal ficou disponível para a organização. |

**Correções anteriores verificadas novamente.** O navegador podia aguardar o início da reprodução antes de preparar o arquivo, enquanto o controle aguardava o vídeo estar pronto. O carregamento agora começa quando a pessoa escolhe carregar ou compartilhar o vídeo. O rótulo **Sair da reunião** identifica o fim do acesso do convidado. **Recolher** mantém a participação e oculta a conversa.

O armazenamento de anexos permite inclusão e preserva os bytes gravados. Em uma rodada anterior, a tentativa de remover o arquivo falhou por falta de permissão de exclusão. A correção preserva essas permissões e cifra cada envio com uma chave própria. Ao retirar o vídeo, o estado ativo perde a chave. Ao fechar a reunião, o estado colaborativo é esvaziado. O teste verificou a recusa de leitura posterior e a permanência dos bytes cifrados. A expiração do grupo impede a consulta e a próxima gravação atualiza o estado persistido. A política de retenção de arquivos e cópias de segurança ainda precisa de definição operacional.

Quatro testes de integração adicionais cobriram isolamento de canais e conversas, remoção de convidados, alteração simultânea das notas, controle de autoria dos traços, voto repetido e acesso ao vídeo por grupo. Esses testes integram a contagem da regressão. A verificação focada de nove casos da sala também inclui dois testes gerais de configuração de mídia e permissões.

**Limites.** A lista indica a admissão pelo convite e pode incluir alguém desconectado. A troca de canal reinicia os dispositivos desligados. A sincronização de vídeo depende da latência e das permissões do navegador. O envio aceita até dez vídeos por reunião, com limite de 8 MB por arquivo. O ensaio usou WebM local. Não foram validados um MP4 real, reprodução remota, dispositivos físicos, compartilhamento de tela entre redes, gravação privada, anexos ou conversas privadas. A configuração de chaves da demonstração externa permanece fora da interface da reunião.

## Do recebimento à reserva

No ensaio inicial de validade do armazém, a liberação verificou apenas a data da onda e deixou passar um pedido programado para depois do vencimento. A correção considera a data atual, a da onda e a última data de pedido de cada lote, prevalecendo a mais distante. A conferência ocorre antes de alterar qualquer saldo. Lotes avulsos com validade informada também passam por essa verificação. O cancelamento mantém a devolução da reserva disponível mesmo depois do vencimento.

| Etapa | Verificação |
|---|---|
| Cadastros | Produto, fornecedor, transportadora, armazém e endereço com criação, consulta, edição e exclusão. Busca por SKU e por documento. O teste de integração verificou o bloqueio de código duplicado, a transferência de uma posição para outra e a proteção de endereço ocupado. |
| Importação | Downloads dos modelos CSV e XLSX para seis cadastros e pedidos. Cada cadastro foi enviado em CSV, confirmado, reenviado sem duplicação e arquivado. A leitura de planilhas verificou Excel de produtos, TXT de endereços e CSV de pedidos. Os ensaios conferiram duplicidade, mudança de saldo entre prévia e confirmação e isolamento por filial. |
| Recusa no Chrome | Duas linhas de quatro unidades para seis disponíveis. O sistema apontou o erro sem permitir confirmação nem criar o primeiro pedido. |
| Divisão por lote | Uma linha de quatro unidades gerou dois pedidos. O lote B, com vencimento mais próximo, forneceu três. O lote A forneceu uma. A confirmação da planilha manteve o saldo livre. Nos testes .NET, FIFO priorizou a entrada mais antiga e FEFO priorizou o vencimento mais próximo, sempre dentro do depositante escolhido. |
| Ocupação e cancelamento | A liberação reservou as quatro unidades. O mapa mostrou um endereço ocupado com dois lotes. A pesquisa e o CSV identificaram ambos. No celular o conteúdo coube em 390 px. Depois do cancelamento, cada lote voltou a ter três unidades livres. |

[Recusa por saldo](armazem-recusada.png) · [Prévia por lote](armazem-previa.png) · [Bloqueio pela data do pedido](onda-validade.png) · [Ocupação](armazem-ocupacao.png) · [Mapa no celular](armazem-celular.png)

O fluxo de planilha aceita até 200 linhas e 3 MB por arquivo, com confirmação da prévia em até 20 minutos. A seleção automática exige um produto cadastrado e lotes vinculados ao SKU. Cada fração fica em um pedido próprio. Na inclusão manual a escolha do lote continua explícita. O mapa conta endereços ativos com estoque físico. Os locais avulsos ficam separados e a capacidade em paletes é informativa.

## Painel e vendas de Óticas

O painel da filial apresenta as vendas de hoje, da competência escolhida, do mês anterior, do mesmo mês do ano anterior e dos últimos 12 meses. A meta é a soma das metas de loja da competência. As ocorrências do dia e os saldos da carteira aberta continuam atuais ao trocar a competência.

| Verificação | Resultado |
|---|---|
| Venda no Chrome | O ponto de venda pré-selecionou uma unidade da armação de R$ 100,00. O desconto de 10% resultou em R$ 90,00 vendidos. O cliente usou R$ 15,00 de crédito e pagou R$ 75,00 no Pix. |
| Conferência do painel | O teste comparou o acumulado antes e depois. O total do mês aumentou R$ 90,00 e uma venda. Os comparativos de outros meses permaneceram iguais. A base preserva os demais ensaios, então as capturas mostram valores acumulados. |
| Estoque e acompanhamento | O disponível passou de três para duas unidades, abaixo do mínimo de três. Os alertas de validade, estoque, aniversário e pós-venda estavam presentes. A consulta de estoque abriu pelo cartão a 390 px. |
| Caixa e exportação | A venda, o estoque e o extrato foram filtrados pelo identificador do teste. Os três arquivos CSV continham os valores exibidos. O caixa registrou R$ 75,00. |
| Crédito e parcelas | Os testes com MySQL verificaram crédito por cliente e validade, consumo pelo vencimento mais próximo, novo cashback, pagamento integral em crédito sem entrada fictícia e baixa parcial de R$ 20,00 sobre R$ 90,01. A projeção manteve R$ 70,01 em aberto. |
| Itens e regras | A confirmação somou linhas repetidas do mesmo produto antes de baixar estoque. A suíte conferiu recusa por saldo, preços negociados, ajustes fixos e percentuais, simulação da comissão individual e serviço sem estoque. |
| Perfis e filial | O técnico recebeu acesso clínico individual durante o ensaio e perdeu o acesso após a revogação. O administrador sem essa permissão recebeu HTTP 403 para os relatórios clínicos, inclusive na exportação e API testadas. Os aniversários foram conferidos na virada do ano, em 28 de fevereiro e em outra filial. |
| Consultas | As 25 visões especializadas abriram pela página e pela API. As 23 tabulares exportaram o mesmo número de linhas e os 40 atalhos distintos do painel e da central de relatórios responderam com HTTP 200. |

No Chrome, o teste associou uma profissional a um cliente, editou a cidade, confirmou a permanência do vínculo e arquivou os dois registros de teste. O formulário de exame ofereceu os profissionais ativos da filial sem expor a ficha salarial ao técnico.

[Painel](painel-oticas.png) · [Painel a 390 px](painel-oticas-celular.png) · [Vendas](oticas-vendas.png) · [Estoque](oticas-estoque.png) · [Caixa](oticas-caixa.png) · [Ficha de cliente](oticas-cliente.png) · [Ficha no celular](oticas-celular.png)

### Regras que ainda dependem de aceite

O cashback gerado vence em 30 dias. A comissão simulada usa o valor dos itens após ajustes da linha e antes dos ajustes gerais. O resultado financeiro representa caixa e saldos em aberto. Produtos usam a validade do cadastro. Vendas antigas sem data utilizam a última alteração como referência. Sem itens históricos identificáveis, essas vendas ficam fora da apuração por produto. As regras comerciais e as exceções precisam de aceite funcional.

## Regressão conjunta

A solução compilou sem avisos ou erros. Os **692 testes .NET** passaram, sem falhas e sem casos ignorados. O total inclui dez testes de acesso e planos, 26 testes de Contabilidade, dos quais sete cobrem o Diário, o portal de XML e a carteira fiscal, 15 de Recarga e OCPP, 43 de Advocacia, incluindo 14 de automação e roteiros, oito de pesquisa e seis de atendimento a dúvidas, 78 de Logística, incluindo 12 de documentos de transporte, nove de frota, seis de armazém, 13 de transporte, nove de equipe, quatro de portal e administração, nove de motorista e rastreamento, sete de NF-e, etiquetas e rastreio e um de conferência de doca, 17 de Editais, dos quais oito cobrem as novas consultas públicas, 30 de Óticas e sete específicos de Videoconferência. Também estão incluídos nove testes de notas dos escritórios, os cinco testes de remetente compartilhados por Advocacia e Óticas e os três de cobrança e menu da loja. Na varredura HTTP, cada um dos sete produtos completou um ciclo de cadastro, consulta, edição e exclusão. A conferência dos formulários de criação verificou a presença e a unicidade dos controles definidos para a tela e para as grades.

| Módulo | Rotinas | Formulários | Controles | Cadastros distintos com CRUD |
|---|---:|---:|---:|---|
| [Logística](../../../docs/rastreabilidade/expansao-inventario.md#logistica) | 97 | 68 | 863 | 67 |
| [Advocacia](../../../docs/rastreabilidade/expansao-inventario.md#advocacia) | 57 | 38 | 310 | 38 |
| [Contabilidade](../../../docs/rastreabilidade/expansao-inventario.md#contabilidade) | 42 | 26 | 219 | 25 |
| [Recarga](../../../docs/rastreabilidade/expansao-inventario.md#recarga) | 30 | 20 | 123 | 19 |
| [Editais](../../../docs/rastreabilidade/expansao-inventario.md#editais) | 5 | 1 | 4 | 1 |
| [Videoconferência](../../../docs/rastreabilidade/expansao-inventario.md#videoconferencia) | 3 | 1 | 6 | 1 |
| [Óticas](../../../docs/rastreabilidade/expansao-inventario.md#oticas) | 119 | 86 | 1.210 | 86 |
| **Total** | **353** | **240** | **2.735** | **237** |

A varredura autenticada executou **241 ciclos de criação, leitura, edição e exclusão em 237 cadastros distintos**. A repetição de quatro cadastros verificou o retorno à busca e à página filtrada. O [resultado detalhado](resultado.json) identifica os cadastros de cada ciclo em `verificacaoHttp[].ciclosCrud`. A varredura usa os formulários HTML e confere a persistência. O teste visual no Chrome cobre os fluxos especificados neste relatório. Os ciclos usam dados válidos e não esgotam todas as combinações de campos.

Três formulários criam operações com regras próprias. A transferência de endereço confirmada muda a localização e preserva o histórico. O lançamento contábil confirmado exige estorno. A sessão de recarga passa pelas ações de controle da operação. Esses três formulários entram na contagem de campos e ficam fora do total de cadastros editáveis.

As 84 verificações de páginas compartilhadas cobriram login, recuperação, segurança da conta, perfil pessoal, administração, aparência, perfis, equipe, permissões, convites, chamados e auditoria em cada produto. Também foi verificado o cabeçalho do CSV de auditoria com filtros por dia e resultado. Os formulários de configuração foram consultados sem salvar mudanças de aparência ou dados da empresa. A verificação da página de aparência usou a rota direta.

### Logística, estoque e frota

O teste HTTP de armazém, transporte e equipe verificou 38 cadastros editáveis, incluindo acesso do depositante, dados fiscais, preferências, recebimento, pedido, onda, devolução, locais, motivos, serviços e ordens de oficina e de transporte. Os vínculos com o fornecedor e a transportadora permaneceram no recebimento e a entrega conservou a transportadora do romaneio. O arquivamento do recebimento zerou o estoque dessa entrada. Em outro lote, a entrega de cinco das 15 unidades manteve dez em estoque após a exclusão de um rascunho de devolução de duas unidades. Em um grupo separado, os cinco cadastros de CT-e e MDF-e passaram pelos quatro passos de CRUD. Outros 23 cadastros de frota passaram pelo mesmo ciclo, incluindo os acessos de motorista, rastreadores GPS e recursos da transportadora.

A conferência cega exigiu nova contagem após a divergência. A recontagem chegou ao operador sem a previsão ou os valores anteriores. A aprovação gerou dois lotes. Na saída, o lote incorreto bloqueou a geração do romaneio. A entrega de cinco unidades e a devolução de duas deixaram 14 unidades físicas e livres.

[Contagem](contagem-operador.png) · [Divergência](conferencia-divergencia.png) · [Recebimento](conferencia-recebida.png) · [Saída](saida-operador.png) · [Conferência de saída](saida-conferida.png) · [Devolução](devolucao-parcial.png)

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

[Saída da viagem](viagem-saida.png) · [Consumo](frota-consumo.png) · [Resultado](frota-resultado.png) · [Histórico do veículo](frota-historico.png) · [Vencimentos no celular](frota-vencimentos-celular.png) · [Consumo no celular](frota-consumo-celular.png)

### Editais

A busca avançada permite combinar objeto, processo, órgão, município, situação publicada e prazo para envio de propostas. A ordenação usa a data de publicação, o encerramento ou o órgão. Os critérios aplicam-se à página recebida e seguem na paginação, no detalhe e no CSV. A falta de prazo conhecido exclui a publicação dos filtros de prazo. Os testes automatizados conferiram fusos, textos com acentos, registros sem data e rejeição de critérios inválidos. A situação oficial pode continuar como divulgada após o fim das propostas.

A consulta de atas havia retornado HTTP 503 na [rodada anterior](../acesso-e-planos/homologacao-conjunta.md). A verificação atual manteve os mesmos parâmetros e o limite de 25 segundos por requisição.

Na [rodada de documentos de transporte](../documentos-transporte/homologacao-conjunta.md), durante a indisponibilidade do PNCP, a consulta pública de Editais continuou a listar resultados da outra fonte. O detalhe respondeu com HTTP 503 e exibiu o aviso ao usuário. O teste confirmou que voltar à busca preservou o filtro de prazo e a ordenação e que a sequência dos identificadores no CSV foi a mesma da tela.

Na verificação atual, a consulta ao PNCP pela interface pública do Tonni passou sem credenciais. A consulta de 1º e 2 de junho de 2026 devolveu identificador, link e detalhe da contratação e CSV. O teste comparou a sequência de identificadores da página com o arquivo após ordenar por publicação e filtrar propostas encerradas. O filtro por CNPJ na consulta de atas de 1º de junho de 2025 e a exportação de contratos de 1º e 2 de junho de 2025 corresponderam aos órgãos pesquisados. O ensaio confirma os resultados dessas consultas. Ele não mede disponibilidade contínua de cada fonte individual.

[Busca avançada](editais-avancado.png) · [Filtros no celular](editais-celular.png)

### Contabilidade

No Chrome, o teste importou um extrato, conferiu a prévia, conciliou um movimento e testou os bloqueios para desfazer a importação. O saldo no celular foi de R$ 160,00. O teste comparou a DRE de R$ 100,00 na tela e nas exportações para CSV e Excel. Conferiu a obrigação criada a partir de um imposto, as partidas adicionais e o estorno com saldo zero nas três contas envolvidas.

[Prévia](extrato-previa.png) · [Extrato importado](extrato-importado.png) · [Movimento conciliado](movimento-conciliado.png) · [Extrato no celular](extrato-contabil-celular.png)

[Painel](painel-escritorio.png) · [Balanço](balanco-patrimonial.png) · [DRE](dre-contabil.png) · [Posição anual](exercicio-contabil.png) · [Impostos](impostos-apurados.png) · [Partidas adicionais](partidas-adicionais.png) · [Balancete após o estorno](balancete-estornado.png)

### Recarga

O conector OCPP 1.6 simulado repetiu o encerramento de uma sessão de 5 kWh a R$ 2,20. Foi gerada uma única cobrança de R$ 11,00. O sistema impediu o uso de saldo reservado e preservou o cupom ao recusar a baixa. Após rejeitar o saque, o pagamento com desconto consumiu R$ 9,50 e o estorno recompôs os R$ 30,00 da carteira. A consulta de consumo e o CSV filtrado coincidiram. O mapa calculou 1,1 km em linha reta com coordenadas simuladas.

[Mapa](recarga-mapa.png) · [Sessão medida](recarga-sessao.png) · [Cobrança liquidada](recarga-cobranca.png) · [Consumo e receitas](recarga-painel.png) · [Extrato no celular](recarga-extrato-celular.png) · [Extrato após estorno](recarga-extrato.png)

### Advocacia

A agenda manteve o vínculo entre a publicação e a audiência após a edição. O Chrome aplicou filtros combinados e abriu o compromisso a 390 px. No caso de R$ 1.000,00 dividido em três parcelas, o recebimento parcial deixou R$ 800,00 em aberto. A tentativa de repasse acima do valor recebido foi recusada. O repasse de R$ 75,00 e a contrapartida apareceram na posição mensal. A estimativa do caso foi recalculada ao mudar de oito para dez horas.

[Calendário](calendario-juridico.png) · [Agenda no celular](agenda-celular.png) · [Honorários](honorarios-repasse.png) · [Posição mensal](financeiro-mensal.png) · [Extrato](extrato-escritorio.png) · [Custo da hora](custo-hora.png)

### Videoconferência

Duas sessões do Chrome validaram admissão, áudio e vídeo sintéticos, troca e busca de mensagens, pausa, retomada e remoção. Após o encerramento, o convidado perdeu o acesso e o [histórico da reunião](chat-encerrado.png) ficou disponível apenas para consulta. O LiveKit local informou que o gerenciamento de capacidade por CPU estava indisponível no Windows. O ensaio não mediu capacidade de produção.

## Recuperação de referência

O [ensaio anterior](../../homologacao-sete-modulos-2026-12-14/operacao-frota/homologacao-conjunta.md#backup-migração-e-recuperação) restaurou os dados e os anexos das sete aplicações e reaplicou a migração em base isolada. Esta rodada preservou a estrutura do banco e os procedimentos de cópia. O ensaio de restauração não foi repetido. O resultado estruturado identifica o arquivo original e seu SHA-256.

## Virada e reversão locais

A ativação e a reversão foram verificadas no proxy local. A navegação em Videoconferência aguardou o convite, as ferramentas e o chat antes da conexão da mídia. O verificador conferiu os registros das duas configurações, o acesso a saúde e login, o catálogo, os serviços ativos e a liberação das portas no encerramento. A [ocorrência anterior em Videoconferência](../../homologacao-sete-modulos-2026-12-14/acompanhamento-oticas/homologacao-conjunta.md#virada-e-reversão-locais) foi documentada na rodada de acompanhamento em Óticas.

| Configuração | Entradas | Serviços de processamento | Saúde e login dos oito originais | Saúde e login dos sete novos |
|---|---:|---:|---|---|
| Homologação conjunta | 15 | 15 | HTTP 200 | HTTP 200 |
| Reversão | 8 | 8 | HTTP 200 | HTTP 404 |

## Cobertura e limites do aceite

A matriz passou de 1.283 para **1.286 referências com rota candidata**. As três últimas referências são a busca de terceiros, o histórico de veículos por cliente e as dúvidas com apoio de IA local. As **542 observações de escopo** indicam diferenças, requisitos e restrições a conferir em cada vínculo.

O [quadro por módulo](pendencias-sem-rota.md) registra o saldo de referências sem rota e os próximos testes de integração. Uma rota vinculada indica onde examinar a função. A confirmação de equivalência exige conferir os campos, as regras e os resultados relevantes de cada sistema de origem.

| Segmento | Referências | Com rota candidata | Sem rota |
|---|---:|---:|---:|
| Logística | 246 | 246 | 0 |
| Advocacia | 123 | 123 | 0 |
| Contabilidade | 140 | 140 | 0 |
| Recarga | 50 | 50 | 0 |
| Editais | 28 | 28 | 0 |
| Videoconferência | 31 | 31 | 0 |
| Óticas | 668 | 668 | 0 |
| **Total** | **1.286** | **1.286** | **0** |

Na [rodada de emissão dos escritórios](../emissao-profissional/homologacao-conjunta.md), o rastreio dos números vinculados a romaneios ainda não tinha uma rotina própria de preparação de documentos. A nova verificação relaciona 12 fichas da DotCompany Transportadora aos painéis e cadastros correspondentes. O registro de resultados informados não substitui um emissor fiscal.

A cobertura funcional ainda depende de examinar os vínculos parciais, validar as fontes de consulta de pessoas e veículos e avaliar a qualidade dos rascunhos do assistente. A habilitação de um emissor externo e os retornos oficiais das notas dos escritórios ainda exigem homologação própria. Em Logística, ainda faltam a validação com equipamentos reais e as integrações fiscais e de transporte. O painel local recebeu coordenadas fictícias por HTTP. O checklist de viagens registra o resultado geral. A jornada informada no cadastro não gera apuração automática. Pagamentos e parcelamentos de frota são registros internos. A aprovação de produção exige homologação das integrações e dos fluxos aplicáveis no ambiente de destino. A autorização para a virada única continua separada do ensaio técnico.

[Resultado estruturado e integridade das capturas](resultado.json) · [Matriz](../../../docs/rastreabilidade/expansao-inventario.md) · [Procedimentos e critérios da virada](../../../docs/rastreabilidade/expansao.md) · [Recebimento por NF-e](../../homologacao-sete-modulos-2026-12-14/recebimento-nfe/homologacao-conjunta.md) · [Ordens de transporte](../../homologacao-sete-modulos-2026-12-14/ordens-transporte/homologacao-conjunta.md) · [Rodada de frota](../../homologacao-sete-modulos-2026-12-14/operacao-frota/homologacao-conjunta.md)

Para validar a entrega na versão do projeto usada no ensaio, execute `node tests/expansao-evidencias.mjs outputs/homologacao-sete-modulos-2026-12-15/consultas-escritorio`.

Se o projeto já mudou, execute `node tests/expansao-evidencias.mjs --historico outputs/homologacao-sete-modulos-2026-12-15/consultas-escritorio`. O verificador descompacta a [matriz](referencias/expansao-inventario.md.gz) e o [catálogo](referencias/ExpansionCatalog.json.gz) desta entrega e exige os hashes SHA-256 do ensaio. Esse modo confere o resultado arquivado. A homologação de código alterado exige outra execução dos testes.

Para conferir também a origem dos dados, informe como segundo argumento a pasta de trabalho desta rodada. São 23 registros de execução, 31 TRX aprovados e cinco TRX de comparação. Estes incluem a falha de preparação da inscrição da OAB, a falha de leitura do esquema da DPS, a falha de seleção de romaneio e o par de fechamento de tarefas e docas preservado na [rodada de motoristas](../motoristas-e-rastreio/homologacao-conjunta.md). O verificador confere os hashes SHA-256 e o resultado da repetição. Os originais podem ser eliminados após a conferência e o aceite das evidências. O pacote no projeto continua verificável com o primeiro argumento.
