# Operação e publicação do Tonni

## Implantação por segmento

O [Dockerfile](../infra/Dockerfile) gera uma imagem com a web e o worker. Use uma instância web e uma instância worker por segmento. O catálogo público usa a aplicação web com `Tonni__Product` vazio. O proxy deve preservar o caminho original nas oito pastas e encaminhar o esquema e o host externos corretamente. Restrinja a confiança dos cabeçalhos encaminhados ao proxy conhecido. Proteja os serviços de aplicação, bancos e armazenamento na rede privada.

```powershell
docker build -f infra/Dockerfile -t tonni:versao .
```

| Aplicação | Configuração |
|---|---|
| Web | `Tonni__Product`, `Tonni__Database`, `Tonni__PublicOrigin` e `Tonni__KeyDirectory`. Persista o diretório de chaves por segmento e restrinja sua leitura à web e ao worker. |
| Proxy | Configure `Tonni__ProxyAddress` e `AllowedHosts`. Termine HTTPS no proxy e preserve o prefixo de cada segmento nas requisições. |
| Arquivos | `Tonni__S3Endpoint`, `Tonni__S3AccessKey`, `Tonni__S3SecretKey`, `Tonni__ScannerHost` e `Tonni__ScannerPort`. Use credencial limitada ao bucket privado `tonni-{segmento}`. A aplicação exige o scanner em produção. |
| Worker | `Tonni__Product`, `Tonni__WorkerDatabase`, `Tonni__KeyDirectory` e `Tonni__Smtp__Host/Port/From/Ssl/User/Password`. Use o mesmo diretório de chaves da web do segmento para processar os e-mails protegidos. Execute `dotnet /app/worker/Tonni.Worker.dll` como processo do worker. |
| Integrações | `Tonni__OpenRouteKey` para rotas. Em SST, configure `Tonni__Esocial__BatchSchema` com o XSD oficial de envio e `Tonni__Esocial__EventSchemas` com a pasta dos leiautes oficiais de eventos na web e no worker. Forneça ao worker de SST as credenciais dos perfis de transmissão conforme a seção abaixo. Defina `Tonni__IntegrationEnvironment` no worker com o ambiente de diagnóstico da instância. |

O acesso por usuário e senha usa a autenticação própria em `/{segmento}/login`. Provisione usuários por convite. A fila da equipe fica em `/{segmento}/atendimento`. Consulte o [guia de autenticação](autenticacao.md) para a transição, as concessões do esquema e a homologação na VPS.

### Virada conjunta dos sete novos módulos

O catálogo e o proxy público devem passar de oito para 15 produtos na mesma janela. Os segmentos incluídos são Logística, Advocacia, Contabilidade, Recarga, Editais, Videoconferência e Óticas. Consulte o [estado da implementação e da homologação](rastreabilidade/expansao.md).

1. Em homologação privada, use `Tonni__ExpansionMode=homologacao` no catálogo e nas instâncias web dos sete produtos. No proxy local, use `TONNI_EXPANSION_MODE=homologacao`. Valide as rotas pelo proxy de homologação, inclusive o upgrade WebSocket de Recarga e a consulta pública de Editais. Registre as evidências de aceite por segmento e da regressão dos oito produtos em operação.
2. Antes da janela, registre a versão da imagem, a revisão da configuração do proxy e a lista de migrações. Faça backup consistente do banco, dos objetos privados e das chaves. Confira o ensaio de restauração em ambiente isolado. Aplique `--migrate` para cada produto novo com `TONNI_PRODUCT` e a conexão administrativa, confira a versão registrada e valide o acesso das contas web e worker. Prepare e teste as sete instâncias com acesso restrito e mantenha os envios externos de produção suspensos até a liberação.
3. Após o aceite conjunto e a autorização da janela, prepare uma instância candidata do catálogo com `Tonni__ExpansionMode=publicado` e conte as 15 entradas em rede privada. Configure `Tonni__ExpansionMode=publicado` nas sete instâncias candidatas. Ative uma única revisão do proxy que direcione a raiz para o catálogo candidato e encaminhe os sete novos prefixos. Confira o catálogo público, as 15 rotas de saúde, o login, a consulta pública de Editais e as filas antes de liberar os envios e integrações externas.
4. Em caso de falha nessa verificação, aplique a revisão anterior do proxy e do catálogo de oito produtos. Interrompa ingressos de integração e envios externos dos sete novos módulos. Preserve tabelas, filas e anexos para conferir os efeitos já gravados. Valide novamente os oito produtos em operação e registre o ponto da falha, os efeitos pendentes e os cenários que exigem novo aceite.

## Códigos de ordens e chamados

Ordens e chamados usam códigos com duas letras e três dígitos nas oito pastas. Ao chegar a `OP999`, a próxima ordem usa `OQ001`. Em chamados, `CH999` passa a `CI001`. A lista, a ficha e o vínculo para abrir o registro usam o mesmo código.

Use a busca da carteira de ordens ou dos chamados para localizar referências anteriores. Um número antigo como `OP26800` encontra a ordem que hoje aparece como `PP826`. A referência anterior da ordem no formato `OP-27F49B55` e a do chamado no formato `SUP-27F49B55` também podem ser pesquisadas. A consulta aplica as permissões do produto, da empresa e da filial.

## Abertura e resposta de chamados

Abra **Suporte Técnico** pelo topo ou pelo menu do segmento. O modal mostra a empresa e a filial em que o chamado será registrado. Preencha o assunto, a categoria, a prioridade e a descrição. A conversa aceita anexos na abertura e em cada resposta, até 3 MB por envio. O histórico mostra autor, data e hora, situação e os anexos de cada mensagem.

Quando um anexo é recusado, o formulário apresenta a mensagem de validação e conserva o texto e os arquivos selecionados. Remova ou substitua o arquivo indicado e envie novamente. Se a filial mudou desde a abertura do modal, abra o suporte no contexto em que o chamado deve ser registrado. O servidor verifica essa filial antes de gravar. Se outra pessoa atualizar o chamado enquanto você escreve, selecione **Atualizar conversa**. O Tonni carrega o histórico recente e preserva o texto e os anexos selecionados. Confira as novas mensagens antes de enviar. Se o chamado tiver sido cancelado, a atualização mantém o rascunho no formulário. O envio exige reabrir o chamado.

Se o envio ficar sem confirmação, reenvie pelo mesmo formulário com o mesmo assunto, descrição e anexos. O Tonni recupera o protocolo se a operação já foi gravada. A mesma chave vinculada a dados diferentes gera um conflito. Para uma nova abertura, use um novo formulário.

Clientes da API podem enviar `operation` como UUID no formulário multipart de `POST /{segmento}/api/v1/chamados`. Reutilize o UUID ao repetir a mesma abertura. O servidor devolve o mesmo identificador com `201 Created`. As chaves pertencem ao autor e à filial. A revisão do esquema de cada produto mantém as chaves dos chamados novos e preserva os protocolos e anexos anteriores.

A lista do solicitante fica em `/{segmento}/chamados` e a fila da equipe Tonni em `/{segmento}/atendimento`. A equipe autorizada registra respostas e acompanha **Aberto**, **Em atendimento** e **Resolvido**. As imagens têm prévia privada. A consulta e o download verificam a autorização para o chamado na filial ou na fila do segmento.

A regressão `node tests/local-support-actions.mjs` usa hosts de loopback no MySQL local e um armazenamento de anexos simulado. Configure `TONNI_LOCAL_ROUTE_ORIGINS` com os endereços por segmento e `TONNI_LOCAL_SUPPORT_SCENARIOS` com o caminho do JSON fictício. Cada entrada por segmento fornece `company`, `head`, `other`, `owner` e `support`. As duas contas de teste fornecem `user`, `password` e `name`. O responsável deve ter acesso de suporte a duas filiais do cenário e a conta de atendimento deve estar autorizada a usar a fila do segmento.

## Migração e provisionamento

Crie um banco MySQL `tonni_core`. Cada produto usa tabelas com seu próprio prefixo, como `seguranca_ordem`. O provisionador registra a versão do esquema em `tonni_schema` e aplica permissões por tabela. Use credenciais distintas para a web, a fila e a administração. A web verifica empresa e filial por filtros de consulta e pela autorização do serviço. A conta do worker recebe as concessões das filas e das tabelas necessárias às tarefas do próprio produto. O catálogo público dispensa banco. [Provisionador](../src/Tonni.Worker/LocalBootstrap.cs)

Configure a conexão administrativa ao banco em `TONNI_MIGRATION_DATABASE` e o segmento em `TONNI_PRODUCT`. Execute `dotnet /app/worker/Tonni.Worker.dll --migrate` antes de ativar a imagem. A opção `--empresa` também cria uma empresa e sua matriz e enfileira o convite do administrador. Use `TONNI_PROVISION_COMPANY`, `TONNI_PROVISION_CNPJ`, `TONNI_PROVISION_CITY`, `TONNI_PROVISION_ADMIN_EMAIL`, `TONNI_PUBLIC_ORIGIN` e `TONNI_KEY_DIRECTORY`. O aceite valida o link enviado ao e-mail do destinatário.

A versão 23 de Dedetização acrescenta as colunas opcionais `seller_id` e `seller_name` a `dedetizacao_manejo_oportunidade` e `dedetizacao_manejo_orcamento`. Aplique a migração antes de iniciar a web. As concessões existentes cobrem as colunas. Os registros migrados começam sem vendedor e mantêm a autoria registrada na auditoria. O cliente de API pode consultar opções em `GET /dedetizacao/api/v1/oportunidades/vendedores`, usar `sellerId` para indicar o vendedor e enviar o UUID de zeros para remover uma atribuição. O parâmetro `vendedor` do relatório usa o mesmo UUID de zeros para consultar registros sem atribuição.

A versão 24 de Dedetização adiciona `pest_type` ao endereço da filial e cria a tabela `dedetizacao_manejo_local_revisao`, vinculada a oportunidades, orçamentos, visitas e inspeções. Aplique a migração e conceda `SELECT, INSERT` nessa tabela à conta web do segmento antes de iniciar a instância. Os campos novos são opcionais para registros anteriores. A API `GET /dedetizacao/api/v1/relatorios/atendimento` recebe `cidade`, `uf`, `tipoLocal`, `local` e `situacao` nas visões de atendimentos e finanças. Na visão de atendimentos, use `data=agenda` ou `data=realizacao`. O recorte vale para JSON, CSV e PDF.

A versão 25 de Dedetização registra o primeiro vínculo do cliente com a filial em `dedetizacao_cliente_unidade.pest_registered_at`. A migração usa a data do primeiro salvamento da filial quando o histórico de auditoria corresponde à versão do vínculo. Fichas sem data comprovável continuam disponíveis em **Todos os períodos**. A API `GET /dedetizacao/api/v1/relatorios/clientes` aceita `inicio`, `fim`, `todos=true`, `nome`, `tipo`, `cidade`, `uf`, `page` e `formato=csv|pdf`. A consulta exige as permissões de relatórios e clientes na filial atual. As concessões existentes cobrem a coluna.

A versão 26 de Dedetização adiciona `phone` a `dedetizacao_manejo_oportunidade` e cria `dedetizacao_manejo_conversa`. Aplique a migração e conceda `SELECT, INSERT, UPDATE` na nova tabela à conta web do próprio segmento. O histórico fica sob `/dedetizacao/api/v1/oportunidades/{id}/conversas`. Use `operation` único para criar e `version` para editar, arquivar e restaurar. As datas e horários informados no formulário são de Brasília. O relatório `GET /dedetizacao/api/v1/relatorios/origens` aceita `inicio`, `fim`, `todos=true`, `origem`, `q`, `page` e `formato=csv|pdf`. O perfil Administrador precisa das permissões de operações e relatórios. A permissão financeira libera os orçamentos e os valores.

A versão 27 acrescenta `treated_area` a `dedetizacao_manejo_visita` e cria `dedetizacao_manejo_compra_produto` e `dedetizacao_manejo_servico_custo`. Conceda `SELECT, INSERT, UPDATE` nas duas tabelas à conta web de Dedetização após a migração. A API registra compra, prévia e estorno sob `/dedetizacao/api/v1/produtos/lotes/{id}/compras`. Use `operation` por lançamento e `version` do lote. Em `/dedetizacao/api/v1/visitas/{id}/concluir` e `/dedetizacao/api/v1/visitas/{id}/area`, `treatedArea` é a área em m². A consulta em `/dedetizacao/api/v1/relatorios/custo-produtos` aceita `inicio`, `fim`, `page` e `formato=csv|pdf`. As referências de comparação ficam em `/dedetizacao/api/v1/relatorios/custo-produtos/servicos`.

A versão 28 de Dedetização cria `dedetizacao_manejo_despesa_parcela`, preenche a parcela inicial a partir da despesa anterior e vincula as baixas pela empresa, filial, despesa e número da parcela. Aplique a migração antes de iniciar a nova web e conceda `SELECT, INSERT, UPDATE, DELETE` à conta web de Dedetização na tabela de parcelas. Faça a cópia de segurança das parcelas junto com as despesas e suas baixas. A edição do plano de uma despesa é permitida antes da primeira baixa.

A versão 32 de Dedetização acrescenta `pest_issuer_json` à tabela `dedetizacao_unidade`. Execute `--migrate` com `TONNI_PRODUCT=dedetizacao` antes de subir a web. A aplicação usa as concessões existentes da tabela. Inclua a coluna e o chaveiro da web no backup do segmento. `GET /dedetizacao/api/v1/configuracao/emitente` retorna `details`, o indicador de CPF cadastrado e a versão da unidade. O PUT recebe `details`, `version`, `representativeCpf` para substituir e `clearCpf` para remover. A auditoria registra a operação, o autor e a filial. Os PDFs emitidos ficam no histórico da ordem ou na central de documentos.

A versão 29 de Dedetização acrescenta pessoa, competência, categoria e fechamento às despesas de comissão. Cria `dedetizacao_manejo_comissao_fechamento`, `dedetizacao_manejo_comissao_item` e `dedetizacao_manejo_comissao_repasse`. A conta web recebe `SELECT, INSERT, UPDATE` na tabela de fechamentos e `SELECT, INSERT` nas tabelas de itens e repasses. O provisionador local aplica essas permissões. Inclua as novas tabelas no backup de Dedetização e restaure com uma imagem compatível com o esquema.

Em `/dedetizacao/api/v1/comissoes`, consulte e exporte por competência, pessoa, busca e situação do fechamento. O formulário de despesa também aceita `commissionCategory`, `commissionMonth` e `commissionPersonId`. Envie competência como primeiro dia do mês e UUID de zeros para voltar a usar o nome do favorecido. `POST /previa` devolve um token com os lançamentos e as respectivas versões para `POST /comissoes`. No repasse, envie a versão, a data, a forma, o saldo em centavos e `operation` único. O servidor revalida a quitação do cliente, grava as baixas de parcelas na mesma transação e devolve o mesmo repasse ao repetir a operação.

Ao atualizar a publicação para a versão com emissão por etapa, conceda `SELECT, INSERT` na tabela `{prefixo}_ordem_documento` à conta web do próprio produto. Confirme a consulta, a emissão registrada e o download com essa conta em homologação.

Para a atualização de equipe, conceda `SELECT, INSERT` na tabela `{prefixo}_convite_unidade` e `SELECT, INSERT, UPDATE` em `{prefixo}_perfil_permissao` à conta web do próprio produto. A homologação pode usar o envio local de e-mail para confirmar convite, aceite em mais de uma unidade e a revogação de um vínculo específico.

Em SST, `GET /sst/api/v1/equipe/usuarios` lista os vínculos da empresa atual e das unidades administradas. Use `unidade`, `q`, `login`, `nome`, `empregador`, `perfil`, `ativo`, `ordem`, `page` e `size`. Ordene por `nome`, `login` ou `empregador` com o prefixo opcional `-` para inverter. O retorno inclui os totais e o login local quando disponível. A aplicação usa a estrutura vigente e registra a consulta com a ação `sst.equipe.usuarios_listar`.

A versão 28 de SST acrescenta `sst_arquivo_digital` e `sst_arquivo_digital_revisao`. A conta web recebe `SELECT, INSERT, UPDATE` na ficha e `SELECT, INSERT` nas revisões. A chave composta do estabelecimento preserva o vínculo ao empregador da filial. As revisões referenciam os objetos privados em `tonni-sst`. A cópia de recuperação de SST precisa incluir esse bucket e as tabelas. A API em `/sst/api/v1/arquivo-digital` usa `multipart/form-data` no cadastro e na edição, com o JSON da operação no campo `dados` e o binário no campo `arquivo`.

A versão 29 de SST cria `sst_laudo_tecnico` e `sst_laudo_tecnico_revisao`. A conta web recebe `SELECT, INSERT, UPDATE` na carteira e `SELECT, INSERT` nas revisões imutáveis. Cada revisão guarda as fontes e o modelo usados na publicação e aponta para o PDF no Arquivo digital. A API em `/sst/api/v1/laudos` exige a versão do rascunho, o identificador da operação e o resumo criptográfico da prévia para publicar.

A versão 30 de SST cria `sst_esocial_empregador` e `sst_esocial_certificado_conferencia`. A migração concede leitura, inserção e atualização à web no perfil e leitura e inserção no histórico. O worker lê o perfil e os vínculos autorizados e registra o resultado da conferência. Os serviços em `/sst/api/v1/config-esocial` compartilham as permissões e validações da interface.

A versão 31 de SST cria `sst_esocial_evento`, `sst_esocial_evento_revisao` e `sst_esocial_evento_consulta`. A web registra os eventos, revisões e consultas. O worker consulta as fontes e atualiza a revisão associada ao retorno oficial. Atualize a web e o worker de SST antes de habilitar a carteira. Preserve o diretório de chaves compartilhado em backups e reversões. A revisão guarda CPF, XML e dados de origem protegidos pelas chaves do segmento. Os serviços estão disponíveis em `/sst/api/v1/eventos-esocial`.

O painel em `/sst/eventos-esocial/painel` usa o esquema atual e o acesso restrito da web de SST. `GET /sst/api/v1/eventos-esocial/painel` aceita `projeto`, `estabelecimento`, `de`, `ate`, `tipo`, `situacao`, `ambiente`, `q` e `p`. Use datas em `AAAA-MM-DD`. `formato=csv` devolve o resumo agregado com as mesmas restrições e requer Relatórios. A consulta usa a revisão atual e registra auditoria. O painel consulta os eventos gravados no Tonni.

A versão 32 de SST cria `sst_ergonomia_avaliacao`, `sst_ergonomia_revisao` e `sst_ergonomia_risco`. O provisionador concede leitura, inserção e atualização da ficha à web e leitura e inserção nas revisões e vínculos. As chaves compostas restringem os vínculos à mesma empresa, filial, estabelecimento e grupo. Preserve as três tabelas junto ao inventário e ao plano de ação de SST no backup. A interface e a API `/sst/api/v1/ergonomia` usam as mesmas validações de escopo e publicação.

A versão 33 de SST cria `sst_cipa_ciclo`, `sst_cipa_inscricao`, `sst_cipa_eleitor`, `sst_cipa_voto`, `sst_cipa_historico` e `sst_cipa_arquivo`. Inclua essas tabelas, os objetos privados e o chaveiro de proteção de dados de SST no backup protegido. O mesmo chaveiro é necessário para apurar cédulas gravadas antes de uma restauração. A urna usa `/sst/votacao-cipa/{ciclo}` com limite por IP. A gestão fica em `/sst/cipa` e `/sst/api/v1/cipa` e exige sessão e escopo da filial.

A versão 34 de SST cria `sst_atividade_critica`, `sst_permissao_trabalho` e `sst_permissao_trabalho_historico`. O usuário web pode atualizar catálogo e ficha. O histórico permite consulta e inclusão e preserva os bytes dos PDFs. Inclua as três tabelas no backup da base para recuperar as revisões. As APIs em `/sst/api/v1/permissao-trabalho` e `/sst/api/v1/atividades-criticas` usam os mesmos serviços das páginas. Informe datas e horas sem deslocamento nos campos de início, validade e fim de turno. O serviço interpreta o horário de Brasília e grava os instantes em UTC.

A versão 35 de SST acrescenta `sst_denuncia_canal`, `sst_denuncia_responsavel`, `sst_denuncia`, `sst_denuncia_historico` e `sst_denuncia_evidencia`. Preserve as cinco tabelas e o chaveiro de proteção de dados de SST no backup protegido. Relatos, notas e evidências cifradas usam esse chaveiro na leitura. Cada evidência de até 3 MB é verificada e gravada na mesma transação do registro. A pesquisa e o acompanhamento usam resumos limitados ao respectivo escopo. A auditoria registra ações e concessões sem replicar textos, chaves ou arquivos.

A versão 36 de SST acrescenta `sst_contrato_competencia`, `sst_conta_receber`, `sst_conta_receber_parcela` e `sst_conta_receber_baixa` no `tonni_core`. Aplique `--mysql-prepare` para criar as tabelas e as concessões da conta web. Os vínculos incluem empresa e filial. A migração inicia as tabelas vazias e preserva os contratos existentes. Inclua as novas tabelas no backup de SST e os PDFs publicados no backup privado do Arquivo digital. A emissão da mensalidade ocorre sob demanda na web. A publicação do relatório usa o mesmo armazenamento privado e a verificação de arquivos do Arquivo digital SST.

A versão 37 de SST acrescenta `sst_contrato_negociacao`, a etapa comercial e a próxima data de contato ao projeto e o tipo de mídia aos anexos. O histórico é gravado por empresa, filial e projeto. A conta web precisa de `SELECT, INSERT` na tabela de negociação. Aplique a migração antes de iniciar a nova versão web. Os anexos existentes recebem o tipo PDF e permanecem vinculados aos objetos originais no bucket privado `tonni-sst`. Inclua as três tabelas de projeto, arquivo e negociação, além dos objetos do bucket, na rotina de backup.

Use `GET /sst/api/v1/contratos/negociacoes` para a carteira e `POST /sst/api/v1/contratos/{id}/negociacao` para registrar uma etapa. O envio verifica a versão e aceita a repetição do mesmo identificador de operação. As rotas `POST /sst/api/v1/contratos/com-anexos` e `PUT /sst/api/v1/contratos/{id}/com-anexos` aceitam formulário multipart com `dados` em JSON e os campos `documento` e `foto`. O download existente devolve o tipo de mídia do arquivo e valida a permissão a cada acesso.

A versão 38 de SST cria `sst_psicossocial_questionario` e `sst_psicossocial_codigo` com vínculos por empresa, filial, avaliação, estabelecimento e grupo. Execute a migração antes de ativar a web. A conta web recebe `SELECT, INSERT, UPDATE` nas duas tabelas. Inclua as tabelas e o diretório de chaves de SST no backup. A presença da chave original permite baixar novamente os códigos disponíveis de uma coleta aberta.

A versão 39 de SST cria `sst_exame_contato` e `sst_exame_convocacao`. Execute `--migrate` para SST e aplique as concessões do provisionador `--mysql-prepare` antes de iniciar a nova versão da web e do worker. A conta web recebe leitura, inclusão e atualização do contato e leitura e inclusão do histórico de convocações. O worker lê as duas tabelas, atualiza `sent` no histórico e `status`, `convoked_at` e `version` no exame. O worker também lê `id` e `name` da empresa e `id`, `company_id`, `branch_id` e `active` do cadastro para revalidar a autorização e a situação do trabalhador. Preserve as duas tabelas e o diretório de chaves de SST no backup protegido. A web e o worker usam a mesma chave para proteger e recuperar o e-mail cadastrado.

O administrador com permissão de Operações cadastra o contato na ficha do trabalhador ou pelo atalho na ficha do exame. Ele pode solicitar o envio individual ou habilitar o envio em lote na confirmação do planejamento do PCMSO. O lote informa quantos exames entraram na fila e quantos foram agendados sem e-mail. O worker revalida o exame, o endereço e as permissões antes do envio. A mensagem contém apenas data, horário de Brasília e local. O histórico registra fila, envio, desatualização ou falha. O PDF e o registro manual de convocação continuam disponíveis. As rotas com as mesmas validações são `/sst/api/v1/estrutura/trabalhadores/{id}/contato-convocacao` e `/sst/api/v1/exames/{id}/convocacoes`. Em desenvolvimento, `Tonni__Smtp__PickupDirectory` captura a mensagem localmente. Em produção, o worker usa o SMTP configurado.

A versão 40 de SST cria `sst_exame_classificacao`. Execute `--migrate` e aplique as concessões de `--mysql-prepare` antes de atualizar a web. A conta web recebe `SELECT, INSERT` para armazenar revisões vinculadas ao exame e à filial. Inclua a tabela no backup protegido de SST. O GET e o PUT em `/sst/api/v1/exames/{id}/classificacao` exigem Operações e autorização clínica. O PUT recebe `version`, `nature`, `procedure` e `outcome`. A prévia e as exportações em `/sst/api/v1/pcmso/{id}/relatorio-anual` incluem os agregados somente quando quem consulta tem autorização clínica e permissão de Relatórios. Preserve `Cache-Control: no-store` no proxy e mantenha os corpos dessas requisições fora dos logs.

A versão 41 de SST cria `sst_pcmso_cat`. Execute `--migrate` e prepare as concessões antes de atualizar o serviço, com `SELECT, INSERT, UPDATE` para a conta web. Preserve a tabela no backup protegido. A carteira exige Operações, Relatórios e autorização clínica. A API fica em `/sst/api/v1/pcmso/{id}/cat`, com lista e cadastro na raiz, opções em `/opcoes`, consulta e edição em `/{record}` e arquivamento ou restauração em `/{record}/situacao`. O cadastro aceita reenvio com o mesmo identificador e os mesmos campos. Correções e mudanças de situação validam a versão. Configure o proxy para omitir a busca de empregados e o corpo de requisições e respostas nos logs e respeitar `Cache-Control: no-store`.

A versão 42 de SST cria `sst_pcmso_acompanhamento` e `sst_pcmso_doenca`. Aplique a migração e conceda `SELECT, INSERT, UPDATE` somente à conta web de SST. Faça backup protegido das duas tabelas. O relatório e as rotas `/sst/api/v1/pcmso/{id}/acompanhamento/vinculos` e `/sst/api/v1/pcmso/{id}/acompanhamento/casos` exigem Operações, Relatórios e autorização clínica para acessar os registros individuais e os indicadores. GET e PUT de um registro usam seu identificador. O POST em `/{record}/situacao` arquiva ou restaura após verificar a versão. A API de opções usa `/acompanhamento/opcoes`. Preserve `Cache-Control: no-store` e omita a busca pelo trabalhador e os dados de prontuário dos logs.

A versão 43 de SST cria `sst_pcmso_relatorio_emitido`. Após a migração, a conta web recebe `SELECT, INSERT` nesta tabela. Inclua o conteúdo e os arquivos emitidos no backup protegido do produto. A vinculação com o médico responsável usa a credencial profissional cadastrada na revisão do PCMSO e na autorização clínica vigente. O histórico e o download exigem Operações, Relatórios e autorização clínica.

A versão 44 de SST cria `sst_epi_kit`, `sst_epi_kit_item` e `sst_epi_kit_entrega`. A coluna opcional `sst_epi_entrega.kit_issue_id` liga o item confirmado ao histórico do kit para a mesma empresa, filial e trabalhador. A conta web pode alterar o catálogo e seus componentes e consultar e inserir entregas de kits. Inclua as novas tabelas no backup do produto. A confirmação é síncrona, com bloqueio da filial, validação de cada lote e identificador de operação para evitar baixa duplicada. As rotas da API ficam em `/sst/api/v1/epis/kits`.

A versão 45 de SST cria `sst_epi_compra`, `sst_epi_compra_item`, `sst_epi_compra_recebimento` e `sst_epi_compra_rec_item`. O índice composto de `sst_epi_movimento` permite vincular cada entrada à mesma filial e ao mesmo lote. A conta web gerencia o pedido e os itens antes do recebimento e insere recibos e vínculos com os movimentos. Inclua as tabelas no backup de SST. A confirmação exige a versão da compra e um identificador de operação. O atalho de cadastro de lote usa o cache temporário da aplicação, com retomada por usuário, empresa e filial durante 20 minutos. As rotas de consulta, edição, recebimento e comprovante ficam em `/sst/api/v1/epis/compras`.

Na ficha de entrega de SST, `GET /sst/api/v1/epis/fichas` e `GET /sst/api/v1/epis/fichas/previa` aceitam `material=todos`, `material=epi` ou `material=outros`. O recorte padrão é `todos`. O mesmo parâmetro pode filtrar `GET /sst/api/v1/epis/estoque`. Prévia, PDF e protocolos usam as entregas confirmadas no período e as permissões da filial. Os originais retroativos sem classificação ficam disponíveis em Todos. Protocolos de kits com tipos diferentes também ficam em Todos, pois contêm a ficha integral assinada.

A migração SST 84 → 85 acrescenta `is_ppe` a `sst_epi_lote` e `sst_epi_entrega` e mantém o histórico anterior como EPI. Execute `--migrate` com `TONNI_PRODUCT=sst` antes de atualizar a web. As permissões existentes dessas tabelas atendem à alteração. O cadastro de lotes aceita `isPpe`. CA informado exige classificação EPI. Novos lotes sem CA ficam como Outros por padrão e podem ser classificados como EPI na ficha pelo administrador. Na edição, omitir `isPpe` preserva a classificação de um lote sem CA. Uma entrega confirmada conserva sua própria classificação, inclusive quando parte de um kit.

A migração 88 → 89 de SST cria `sst_matriz_risco` e `sst_matriz_risco_revisao`, e acrescenta `matrix_revision_id` e `matrix_band` à avaliação. Use `--migrate` com `TONNI_PRODUCT=sst`. O provisionador local concede à aplicação SST leitura, inclusão e atualização da matriz e leitura e inclusão das revisões. A conta da aplicação conserva as concessões existentes sobre `sst_risco_ocupacional`. Inclua as duas tabelas de matrizes no backup do segmento. Avaliações anteriores mantêm a matriz padrão.

`/sst/api/v1/prevencao/matrizes-de-risco` lista e cadastra matrizes. Use `?arquivados=true` para consultar as arquivadas. `GET /opcoes` lista as revisões disponíveis para novas avaliações e aceita `revisao` para manter no seletor a revisão já usada por uma avaliação. No cadastro ou na edição, `cells` contém nove inteiros de 1 a 4, na ordem de probabilidade crescente e depois de gravidade crescente. `PUT /{id}` recebe a versão atual e cria revisão quando o nome ou a classificação é alterado. `GET /{id}` traz o histórico e `POST /{id}/situacao` arquiva ou restaura a matriz. No inventário, `matrixRevision` seleciona o identificador da revisão. Omitir o campo preserva a revisão existente durante a edição. O identificador vazio aplica a matriz padrão. A API aceita uma revisão arquivada quando já estava vinculada à avaliação em edição.

`POST /sst/api/v1/profissionais/situacao-em-lote` recebe `active` e `selection`, com 1 a 25 pares `id` e `version`. A resposta informa `updated`. O mesmo serviço atende a ação individual e a seleção na carteira. A filial é bloqueada durante a validação e a gravação, e cada mudança entra na auditoria. A publicação usa o esquema e as permissões atuais de SST.

A migração 87 → 88 de SST acrescenta `risk_priority` opcional à tabela `sst_risco_ocupacional`. Aplique `--migrate` com `TONNI_PRODUCT=sst` antes de atualizar a web. As permissões da aplicação já contemplam a tabela. No cadastro e na edição da avaliação, `riskPriority` aceita os códigos de 1 a 5 exibidos no formulário. Use `0` para remover a prioridade. Omitir o campo preserva o valor anterior. A migração conserva a avaliação, a situação e a periodicidade dos riscos existentes.

A migração 86 → 87 de SST acrescenta `monitoring` opcional à tabela `sst_risco_ocupacional`. Aplique `--migrate` com `TONNI_PRODUCT=sst` antes de atualizar a web. A conta da aplicação usa as concessões existentes. Os riscos anteriores preservam os campos e ficam sem periodicidade. No cadastro e na edição, `monitoring` aceita `Semanal`, `Mensal`, `Trimestral`, `Semestral`, `Anual` ou `Bienal`. O campo omitido preserva a periodicidade existente. Use `sem-periodicidade` ou uma string vazia para removê-la.

`/sst/api/v1/prevencao/inventario-riscos` e `/sst/api/v1/prevencao/inventario-riscos/matriz` aceitam `cbo` e `monitoramento`. As duas rotas também aceitam `prioridade` de 1 a 5 ou `0` para registros sem prioridade. O parâmetro `situacao` aceita `ativos`, `arquivados` e `todos`. Se `situacao` for omitido, `arquivados` mantém o comportamento anterior. Use `monitoramento=sem-periodicidade` para consultar registros sem valor. A lista e a matriz combinam esses filtros com `q`, `ghe`, `origem`, `filtro` e `arquivados`. O CBO pesquisa as funções do GHE dentro da mesma empresa e filial. As cópias de avaliações em lote preservam a periodicidade.

Use `grupo`, `empregador` e `estabelecimento` na lista e na matriz do inventário. `empregador` recebe o identificador do cadastro do cliente na filial. Os filtros se combinam com `ghe` e com os demais critérios. `GET /sst/api/v1/prevencao/inventario-riscos/recortes` retorna os estabelecimentos com GHE e seus vínculos de empregador e grupo no contexto atual. Essa consulta usa os cadastros existentes na versão 88 de SST.

A migração MySQL 85 → 86 de SST acrescenta um projeto opcional às entregas individuais e aos kits, com vínculo por empresa e filial. A confirmação preserva o código e o nome do projeto na entrega. Os registros anteriores conservam o campo vazio. Nos pedidos de gravação, `project` informa o projeto da entrega. Em rascunhos, omitir o campo preserva o vínculo existente. O identificador vazio remove o vínculo.

`/sst/api/v1/epis/projetos` lista as opções da filial. `/sst/api/v1/epis/fichas` e `/sst/api/v1/epis/fichas/previa` aceitam `projeto`, `pai` para o estabelecimento, `todos` e `outrosProjetos`. A ficha por contrato admite trabalhadores com entrega confirmada nele e a ampliação segue transferências registradas dentro da filial, até 1.000 vínculos. A consulta aplica as permissões existentes de operações e relatórios, além das restrições dos documentos incorporados.

`estabelecimentosInativos=true` libera empregadores e estabelecimentos inativos nas opções do relatório e no recorte de entrega. `trabalhadoresInativos=true` libera trabalhadores arquivados que atendem ao recorte de projeto ou estabelecimento. Os dois parâmetros valem na prévia e no PDF, inclusive para as fichas retroativas. `/sst/api/v1/epis/projetos?relatorio=true` aceita `estabelecimentosInativos`. O parâmetro anterior `inativos=true` continua ativando os dois filtros quando os novos parâmetros são omitidos e um valor novo explícito prevalece para seu próprio filtro. A configuração das opções usa o esquema MySQL existente.

A categoria **Ficha retroativa de EPI** usa as tabelas, as revisões e o armazenamento privado do Arquivo Digital de SST. O cadastro exige trabalhador, estabelecimento, período e PDF válido de até 3 MB. A emissão com `retroativas=true` em `/sst/api/v1/epis/fichas` reúne até 20 originais e 20 MB por solicitação. A prévia usa os mesmos filtros em `/sst/api/v1/epis/fichas/previa`. São aplicadas as permissões de Operações, Relatórios e, quando o documento for clínico, as permissões do Arquivo Digital. O download verifica novamente o resumo SHA-256 de cada arquivo. Inclua os objetos privados do Arquivo Digital no backup. [Especificação de arquivos incorporados ao PDF](https://opensource.adobe.com/dc-acrobat-sdk-docs/standards/pdfstandards/pdf/PDF32000_2008.pdf#page=112)

A versão 46 de SST cria `sst_epi_assinatura` para convites, fichas originais e protocolos. A conta web recebe `SELECT, INSERT, UPDATE` e o worker recebe `SELECT`. Inclua a tabela no backup de SST e use o mesmo conjunto de chaves de proteção no worker e na web. O worker processa `sst.epi_assinatura_codigo` e revalida o contato antes do envio. A página pública `/sst/assinar-entrega-epi` recebe o segredo pelo fragmento do link e usa corpos de requisição para a confirmação. Configure o proxy para respeitar `no-store` e manter corpos, tokens e códigos fora dos logs.

A versão 47 de SST acrescenta `sst_arquivo_digital_regra` e `sst_arquivo_digital_regra_aplicada`. A segunda tabela associa a política à revisão do arquivo pela chave composta de empresa, filial e revisão. Antes de ativar a web, execute `--migrate` em SST e conceda `SELECT, INSERT, UPDATE` na tabela de regras e `SELECT, INSERT` na tabela de aplicações. Na tabela de aplicações, a conta web também precisa de `UPDATE` em `approved`, `reviewer_id`, `reviewer`, `reason` e `decided`. O provisionador local `--mysql-prepare` aplica essas concessões. Inclua as duas tabelas no backup de SST com o Arquivo digital e seus anexos privados.

A versão 48 de SST acrescenta `sst_arquivo_digital_destinatario` e `sst_arquivo_digital_email`. Execute `--migrate` em SST antes de subir a web e o worker. A web precisa de `SELECT, INSERT, DELETE` nos destinatários e `SELECT, INSERT` no histórico de e-mail. O worker lê essas tabelas e atualiza as colunas `sent` e `canceled`. A releitura da regra, do documento, da revisão e da credencial usa as concessões por coluna definidas em `LocalBootstrap.cs`. Inclua ambas as tabelas no backup do segmento.

Os avisos usam o trabalho `sst.arquivo_email` na fila operacional e a configuração `Tonni:Smtp` do worker. Use `Tonni:PublicOrigin` para o endereço HTTPS que aparece no e-mail. Em desenvolvimento, `Tonni:Smtp:PickupDirectory` captura as mensagens em disco. Monitore as falhas e retentativas por filial, usando o identificador da fila para correlacionar o envio com o `Message-ID`. Homologue o SMTP do ambiente antes de habilitar o envio externo.

A versão 49 de SST acrescenta `cipa_cycle_id` opcional em `sst_arquivo_digital`. A chave estrangeira inclui empresa, filial e estabelecimento. A restrição de escopo exige estabelecimento quando o documento possui ciclo e veda a combinação com trabalhador. Antes de subir web e worker, execute `--migrate` em SST. O worker precisa ler `cipa_cycle_id` no Arquivo digital e `id`, `company_id`, `branch_id` e `owner_id` em `sst_cipa_ciclo` para confirmar o acesso a avisos. O provisionador local aplica as concessões.

A versão 50 de SST cria `sst_desvio_categoria` e `sst_desvio_meta` e acrescenta classificação, vínculo observado e prestadora como campos opcionais de `sst_inspecao`. Execute `--migrate` em SST antes de subir a web e conceda `SELECT, INSERT, UPDATE` à conta web nas duas tabelas novas. O provisionador local aplica as concessões. Inclua ambas as tabelas no backup de SST. Os clientes da API que atualizam inspeções podem enviar `updateDeviationContext: true` para substituir ou limpar a classificação e o vínculo observado. Os campos omitidos em requisições anteriores preservam as seleções existentes quando aplicáveis.

A versão 51 de SST cria `sst_informe_risco` e a chave de referência do risco por empresa, filial e estabelecimento. Execute `--migrate` em SST antes de atualizar a web. O provisionador local concede `SELECT, INSERT, UPDATE` à conta web na nova tabela. Inclua a tabela no backup do segmento. A API interna fica em `/sst/api/v1/informes-de-risco`, com painel em `/painel` e CSV em `/exportar`. Mantenha `Cache-Control: no-store` nas respostas.

A versão 52 de SST acrescenta as opções de capa em `sst_laudo_tecnico` e guarda o Word final com imagens em `sst_laudo_tecnico_revisao`. Execute `--migrate` em SST antes de atualizar a web. Inclua ambas as tabelas e os objetos do Arquivo digital no backup. O POST e o PUT de `/sst/api/v1/laudos` aceitam JSON ou `multipart/form-data` com o JSON em `dados` e uma imagem em `capa`. Use `includeCompanyLogo` para controlar o uso do logotipo e `removeCover` para retirar a imagem. O serviço verifica e normaliza o arquivo enviado antes de armazená-lo.

A versão 53 de SST acrescenta configurações de apresentação e vínculos de modelo e profissional em `sst_programa_risco`. `sst_programa_risco_revisao` guarda o Word da emissão junto com o PDF. Execute `--migrate` em SST antes de atualizar a web e inclua ambas as tabelas no backup. A criação e a atualização em `/sst/api/v1/prevencao/pgr` mantêm JSON e aceitam `multipart/form-data` com JSON em `dados` e imagem em `capa`. As opções estão no objeto `program`, que pode ser omitido numa edição para manter a configuração. Use `previa.pdf` ou `previa.docx` no PGR. No download de uma revisão, use `?word=true` para o Word quando `hasWord` estiver disponível.

A versão 54 de SST acrescenta capa e cores em `sst_pcmso_programa` e guarda o Word e a identificação da prévia em `sst_pcmso_revisao`. Execute `--migrate` em SST antes de atualizar a web e inclua ambas as tabelas no backup. A criação e a atualização em `/sst/api/v1/pcmso` aceitam JSON ou `multipart/form-data` com JSON em `dados` e a imagem em `capa`. O objeto `presentation` contém `groupColor`, `examColor` e `removeCover`. Omitir o objeto na edição preserva a apresentação.

Ao publicar um programa por API, consulte `/{id}/previa/dados` e envie o `fingerprint` com a versão e a operação em `/{id}/publicacoes`. A versão e a operação continuam aceitas nos clientes anteriores. Use `?word=true` em `/{id}/previa` e em `/{id}/publicacoes/{revision}` para obter o Word. Consulte `hasWord` no histórico antes de oferecer o download de revisões anteriores.

A versão 55 de SST acrescenta a apresentação da AEP a `sst_ergonomia_avaliacao`, guarda os arquivos das novas revisões em `sst_ergonomia_revisao` e cria o vínculo `sst_ergonomia_arquivo`. Execute `--migrate` em SST antes de atualizar a web. A conta web precisa de `SELECT, INSERT` na tabela de vínculo. O provisionador local aplica essas concessões. Inclua as tabelas e os objetos privados do Arquivo Digital no backup.

A versão 56 de SST acrescenta `weights`, `opened_at` e `ended_at` a `sst_psicossocial_questionario`. Execute `--migrate` em SST antes de atualizar a web. A migração recupera datas de eventos de publicação, encerramento e cancelamento registrados na auditoria da mesma empresa e filial. Campos sem evento conhecido permanecem vazios. Os questionários anteriores usam pesos padrão de 0 a 4 até que um rascunho receba configuração própria. A API aceita `weights` na criação e edição do rascunho. Em edição, omitir `weights` preserva a configuração. Os filtros novos são `empregador` e `grupo`. `POST /sst/api/v1/psicossocial/questionarios/encerrar-selecao` recebe identificadores e versões, e `POST /sst/api/v1/psicossocial/questionarios/resultados.csv` recebe uma lista de identificadores. Cada seleção aceita até 25 questionários da filial.

A versão 57 de SST acrescenta `cpf_hash` e um índice por empresa e filial em `sst_trabalhador_vinculo`. A tabela `sst_trabalhador_cpf_chave` guarda a chave de cada filial protegida pelo diretório de chaves de SST. Execute `--migrate` antes de atualizar a web e conceda `SELECT, INSERT` na nova tabela à conta web. Preserve as duas tabelas e o diretório de chaves de SST no backup. A busca exata usa `POST /sst/api/v1/epis/tablet/buscar` com `search`. Use `GET /sst/api/v1/epis/tablet/{id}` para a ficha do trabalhador. Mantenha o corpo da busca e os valores de `lookupCpf` dos cadastros fora dos logs. A auditoria registra apenas o tipo de busca e o escopo.

A versão 58 de SST cria `sst_pcmso_convocacao_config`, com vínculo ao estabelecimento da mesma empresa e filial. Execute `--migrate` antes de atualizar a web e conceda `SELECT, INSERT, UPDATE` à conta da web na tabela. Inclua a tabela no backup. A fila e o worker usam a rotina existente de convocação de exames. O envio automático é optativo por estabelecimento e começa com a confirmação do agendamento pelo PCMSO. A mudança vale para novos agendamentos. A configuração de SMTP e as chaves para contatos seguem o fluxo das convocações existentes.

Na API, `GET /sst/api/v1/pcmso/conferencia` recebe `unidade`, `situacao`, `falhas`, `page` e `avisos`. O CSV usa `GET /sst/api/v1/pcmso/conferencia/planilha`. A configuração usa `GET` e `PUT` em `/sst/api/v1/pcmso/conferencia/{id}/convocacao`. A prévia do agendamento retorna `automaticNotice`. Envie `automaticVersion` quando for confirmar a versão conferida e `skipAutomaticNotice` para apenas agendar.

A versão 84 de SST acrescenta a data de nascimento protegida em `sst_trabalhador_vinculo` e a configuração do destinatário protegido em `sst_pcmso_convocacao_config`. Também cria `sst_pcmso_empregador_aviso`. Execute `--migrate` em SST. A conta web recebe `SELECT, INSERT` na tabela de avisos. A conta do worker recebe `SELECT` no aviso e na configuração e `UPDATE (sent)` no aviso. Preserve o diretório de chaves compartilhado entre a web e o worker no backup de SST. As datas de nascimento e os endereços ficam fora dos logs e das exportações.

Os protocolos aceitam `ageBands` com `minimumAge`, `maximumAge` e `months`. As faixas são inclusivas e não podem se sobrepor. O ciclo parte do último exame do procedimento. Quando uma nova faixa reduz o prazo, a obrigação pode começar no aniversário, se o intervalo correspondente já tiver decorrido. Uma nova faixa preserva prazo já atingido no ciclo. As faixas são configuradas no PCMSO e preservadas por revisão. O responsável pelo programa define os intervalos segundo os riscos e requisitos aplicáveis. [NR-7 no Ministério do Trabalho e Emprego](https://www.gov.br/trabalho-e-emprego/pt-br/acesso-a-informacao/participacao-social/conselhos-e-orgaos-colegiados/comissao-tripartite-partitaria-permanente/normas-regulamentadoras/normas-regulamentadoras-vigentes/norma-regulamentadora-no-7-nr-7)

O PUT da configuração aceita `notifyEmployer` e `employerEmail`. O worker processa `sst.pcmso_avisar_empregador` e confere a revisão da configuração, a autorização do responsável e os agendamentos ativos do lote. Uma alteração de destinatário deixa o aviso anterior desatualizado. A saída é uma mensagem agregada de logística, por estabelecimento e lote. O transporte usa o SMTP de SST.

A versão 59 de SST cria `sst_exame_valor_revisao`, com vínculo ao exame da mesma empresa e filial. Execute `--migrate` antes de atualizar a web. A conta web precisa de `SELECT, INSERT` na tabela e a rotina de backup deve incluí-la. `GET /sst/api/v1/exames/realizados` lista e agrega o recorte, com as situações `lancados`, `Realizado` e `andamento`. `GET` e `PUT /sst/api/v1/exames/{id}/valor` consultam e registram revisões com permissão financeira e escopo de acesso ao exame. O PUT recebe `operation`, `version`, `amount` e `reason`. `amount: null` retira um valor informado e preserva sua revisão histórica.

A versão 60 de SST cria `sst_treinamento_portal_curso`, `sst_treinamento_portal_revisao` e `sst_treinamento_portal_matricula`. A conta web recebe `SELECT, INSERT, UPDATE` em cursos e matrículas e `SELECT, INSERT` em revisões. Inclua as três tabelas e as chaves em `Tonni__KeyDirectory` no backup. As revisões preservam conteúdo e critérios da publicação. O código de acesso é mostrado uma vez a quem o emite e o MySQL guarda seu resumo criptográfico. O formulário público usa POST, proteção antifalsificação, limitação por IP e uma sessão protegida de 30 minutos. Cada ação revalida o código, a validade, o estabelecimento, a filial e o trabalhador ativo. A API administrativa em `/sst/api/v1/treinamentos/portal` exige sessão administrativa, permissão de operações e contexto de filial. A confirmação da etapa final, a presença e a criação da turma realizada são gravadas juntas.

A versão 61 de SST acrescenta `ppp_classification` e `ppp_shift_rotation` a `sst_laudo_tecnico`. Execute a migração antes de atualizar a web. O contrato de `/sst/api/v1/laudos` recebe o objeto opcional `ppp` com `classification` e `shiftRotation`. O envio do objeto exige uma classificação válida. Uma edição que omite o objeto conserva os valores existentes. As revisões anteriores continuam disponíveis com o conteúdo original. O acesso segue as permissões de Operações e Relatórios da filial.

A versão 62 de SST acrescenta `labels` a `sst_atendimento_clinico` e cria `sst_atendimento_clinico_cobranca`. A conta web recebe `SELECT, INSERT` na tabela de vínculo. Inclua a tabela, o índice de busca protegido por CPF e as chaves de proteção no backup. A API recebe CPF por POST em `/sst/api/v1/clinica/busca-cpf` e retorna um filtro protegido válido por 20 minutos, vinculado ao usuário, à empresa e à filial. As ações em lote validam as versões e as transições de todos os itens antes de gravar. A conta a receber, sua parcela e seu vínculo com o atendimento são gravados na mesma transação. O código do prontuário identifica a cobrança na carteira financeira.

A atualização da carteira de obrigações usa o esquema 62. A consulta e os cartões usam a filial autorizada e a data de São Paulo. O evento `sst.prevencao_acao_concluir` é gravado na auditoria na mesma transação da ação preventiva. O filtro de resolvidas em 90 dias usa esse evento para ações, o encerramento para atividades e a realização para exames. A API `/sst/api/v1/agenda/obrigacoes` retorna itens, totais e indicadores com o mesmo recorte da página.

O registro de atestados usa as tabelas da migração 26. A API de cadastro e edição aceita `confirmRegistration: true` para confirmar o documento ao salvar. A confirmação e a referência ao anexo fazem parte da gravação do registro. A busca de trabalhador usa `POST /sst/api/v1/atestados/trabalhadores/busca`, com `query` e `byCpf`. Requer autorização clínica e operações na filial. No modo CPF, consulta o índice protegido e devolve apenas identificação interna, matrícula, nome e estabelecimento. O painel e as exportações exigem também permissão de relatórios.

Em `/sst/api/v1/ergonomia`, o POST e o PUT aceitam JSON ou `multipart/form-data` com JSON em `dados` e a capa em `capa`. A AEP aceita `presentation.environmentColor` e `presentation.removeCover`. Omitir `presentation` em uma edição mantém a configuração anterior. Use o `fingerprint` da prévia para conferir o arquivo baixado e publicar a revisão. O POST em `/{id}/revisoes/{revisao}/arquivo-digital` registra o PDF publicado. Repetir a operação para a mesma revisão retorna o mesmo documento.

A carteira e a API de assinaturas ficam em `/sst/epis/assinaturas` e `/sst/api/v1/epis/assinaturas`. O download administrativo do protocolo exige Operações, Relatórios e escopo da filial. A emissão com `protocolos=true` anexa comprovantes no mesmo recorte da ficha. Ao marcar as duas opções, o limite combinado é de 20 arquivos e 20 MB.

Na API, a base é `/sst/api/v1/pcmso/{id}/relatorio-anual/emissoes`. O POST em `/revisao` recebe operação, período, considerações e discussão, e retorna o relatório e a confirmação protegida. O POST na base recebe a confirmação. O GET na base lista as emissões. Use `/{issue}` para a edição preservada e `/{issue}/arquivo?formato=pdf` ou `formato=word` para o arquivo original. Preserve as chaves de proteção da web para validar revisões em andamento. Mantenha o conteúdo dos relatórios e códigos de confirmação fora dos logs e honre `Cache-Control: no-store`.

A carteira e a API ficam em `/sst/psicossocial/questionarios` e `/sst/api/v1/psicossocial/questionarios`. A página de participação em `/sst/responder-questionario/{id}` usa limite de requisições por IP e código no formulário. Configure o proxy para honrar `no-store` e manter códigos, cookies e corpos das requisições fora dos logs. A gravação consome o código, soma as escolhas e grava textos opcionais cifrados na mesma transação. A chave cifrada de cada código é descartada após uso ou encerramento.

O relatório de clima usa as tabelas de questionários existentes e registra consulta e exportação na auditoria da filial. A página fica em `/sst/psicossocial/questionarios/relatorios`. A API usa `/sst/api/v1/psicossocial/questionarios/relatorios` e `/sst/api/v1/psicossocial/questionarios/relatorios/exportar?formato=pdf`. Os recortes usam `avaliacao`, `empregador`, `estabelecimento`, `grupo` e `periodo` com os valores `30`, `60`, `90` e `ano`. Página e API exigem administrador com Operações e Relatórios, e retornam `Cache-Control: no-store`.

A migração 63 de SST acrescenta a coluna JSON opcional `question_rules` a `sst_psicossocial_questionario`. Aplique a migração do segmento antes de publicar a aplicação. Os privilégios existentes sobre a tabela cobrem a nova coluna. Coletas sem regras próprias continuam usando suas perguntas, pesos e histogramas anteriores. O endpoint autenticado `/sst/api/v1/psicossocial/questionarios/{id}/pesos` consulta a configuração e aceita atualização em rascunho com versão. A alteração, a reinicialização dos histogramas do rascunho e o registro de auditoria ocorrem na mesma transação. A página pública recebe os rótulos das alternativas de cada pergunta.

A migração 64 de SST cria `sst_psicossocial_resposta_texto` com chave composta de empresa, filial e questionário. A conta web precisa de `SELECT, INSERT, UPDATE, DELETE` nessa tabela. A revisão usa `/sst/psicossocial/questionarios/respostas` e a API `/sst/api/v1/psicossocial/questionarios/respostas`. O `PUT /{id}` recebe peso de −10 a 10 e versão da resposta. Leituras e avaliações são auditadas com o identificador da resposta e o escopo. Os textos ficam cifrados com as chaves de proteção de SST e desvinculados do código de participação. Preserve essas chaves com o banco na recuperação. Cancelar a coleta descarta os textos na transação do cancelamento. O relatório, as exportações e a evidência ergonômica recebem a contagem e a média agregadas após revisão de todas as respostas da pergunta elegível.

As sinalizações de S-2240 usam os dados da versão 64 de SST. A página fica em `/sst/eventos-esocial/sinalizacoes`. A API autenticada usa `GET /sst/api/v1/eventos-esocial/sinalizacoes` para consulta e `POST /sst/api/v1/eventos-esocial/sinalizacoes/preparar` para preparar até 25 PPPs na mesma transação. A consulta usa autorização clínica, Operações e Relatórios na filial. O lote conferido pelo servidor valida o ambiente, a revisão publicada e a versão do rascunho. O CPF informado para um evento novo é gravado cifrado no rascunho do evento. A assinatura e a transmissão ocorrem pelas ações próprias da carteira de eventos.

O formulário público `/sst/relatar/{canal}` usa limite por IP em memória, tokens nos corpos das requisições e respostas marcadas para evitar cache e indexação. Configure o proxy para o mesmo tratamento de cache e para omitir dados de identificação das requisições públicas nos logs, inclusive IP, cookies e corpo. Preserve a confidencialidade também nos backups e no scanner. O canal é configurado em `/sst/denuncias/configuracao`, com API autenticada em `/sst/api/v1/denuncias`.

A versão 23 de Climatização acrescenta `climatizacao_importacao_ativo`. O usuário da web tem leitura e inserção na tabela, que preserva o protocolo, a origem e os vínculos gerados. A aplicação e a API `/climatizacao/api/v1/importacao` conferem a revisão e a filial dentro da transação de gravação. Inclua os comprovantes e as tabelas de cadastro de Climatização no mesmo backup.

A versão 24 de Climatização acrescenta `procedimento_clima`, `procedimento_clima_revisao`, `ordem_procedimento_clima` e a referência opcional na rotina. Aplique a migração no `tonni_core`. A conta web gerencia modelos e insere revisões e vínculos. A conta do worker lê os modelos e revisões e insere o vínculo da ordem gerada por rotina. Inclua as revisões e seus vínculos no backup do segmento.

A versão 25 de Climatização acrescenta `climatizacao_oportunidade_clima`, `climatizacao_orcamento_clima` e `climatizacao_orcamento_clima_evento` no `tonni_core`. A conta web gerencia os registros comerciais e acrescenta eventos ao histórico. As chaves de empresa e filial ligam as oportunidades a clientes e ordens, e os orçamentos às oportunidades, aos equipamentos e à conversão. O aceite com geração de ordem e a conversão em contrato gravam o vínculo na mesma transação da operação.

A versão 26 de Climatização cria `climatizacao_portal_clima_link` e acrescenta o local ao orçamento e um índice de escopo ao documento emitido. A chave gerada do equipamento da ordem usa o local do registro histórico. A conta web gerencia os links e registra a auditoria. O banco guarda o resumo criptográfico da chave e a versão em PDF compartilhada. Inclua essa tabela no backup do segmento.

A versão 29 de Climatização cria `climatizacao_classificacao_modelo` e adiciona `manufacturer_id` e `equipment_type_id` ao modelo. As chaves incluem empresa e filial. A migração vincula os valores textuais existentes, cadastra os cinco tipos iniciais por filial e mantém as colunas textuais usadas pela API e pelo histórico. A conta web recebe `SELECT, INSERT, UPDATE` na tabela de classificação. Inclua essa tabela e o modelo no backup do segmento. Aplique o provisionador MySQL antes de iniciar a nova versão web.

A versão 30 de Climatização cria `climatizacao_garantia_clima_regra` no `tonni_core` e acrescenta `automatic` aos termos existentes, inicializado como falso. A migração mantém as filiais sem regras até o primeiro cadastro. A conta web recebe `SELECT, INSERT, UPDATE` na tabela de regras. Aplique a migração e as concessões antes de atualizar a aplicação e inclua a tabela no backup do segmento.

A versão 31 acrescenta `warranty_id` à tabela `climatizacao_portal_clima_link`. A chave estrangeira vincula o termo à mesma empresa e filial. O banco exige uma única origem por link, entre documento de etapa, orçamento e garantia. Links anteriores mantêm a origem e a chave. A conta web usa as concessões existentes. O arquivamento da garantia ou da ordem revoga os links do termo na mesma transação da alteração.

A versão 32 cria `climatizacao_recorrencia_clima` e acrescenta a origem e a categoria aos lançamentos. A chave estrangeira inclui empresa e filial, e o índice único garante um lançamento por recorrência e vencimento. O cliente passa a ser opcional para as recorrências avulsas. A conta web recebe leitura, inserção e atualização na tabela de recorrências. A conta do worker recebe leitura e pode atualizar apenas `job_id`. Na fila, `clima.gerar_recorrencia` revalida a permissão financeira do autor da automação antes de gerar. Inclua a nova tabela na migração, nas concessões e no backup do segmento.

A versão 33 cria `climatizacao_regra_comissao_clima` e vincula regras, custos de comissão e despesas de repasse por empresa e filial. Os custos guardam a revisão, a base e a taxa aplicadas. O índice único da despesa exige um repasse por comissão. A conta web recebe `SELECT, INSERT, UPDATE` na tabela de regras. A apuração no fechamento e as gravações do financeiro usam as transações e a auditoria existentes. Inclua a nova tabela no backup do segmento.

A versão 34 cria `climatizacao_renovacao_contrato_clima` e acrescenta `contract_renewal_id` a `climatizacao_lancamento_clima`. A chave estrangeira exige o mesmo contrato, empresa e filial. Termos confirmados são imutáveis, com leitura e inserção pela conta web. A conta do worker recebe leitura para aplicar os valores por vigência nas mensalidades. A transação que confirma a renovação atualiza a vigência, preserva o termo e reagenda as rotinas e as mensalidades aplicáveis. Inclua a nova tabela no backup do segmento.

A versão 35 cria `climatizacao_renovacao_clima_assinatura` no `tonni_core`. A conta web recebe leitura, inserção e atualização. A conta do worker recebe leitura. A chave da renovação inclui empresa, filial e contrato. Inclua a tabela e o diretório de chaves do segmento no backup. A web e o worker devem usar o mesmo `Tonni__KeyDirectory` para proteger destinatário, códigos e comprovação temporária. Configure o endereço externo em `Tonni__PublicOrigin` e o SMTP no worker. Em desenvolvimento, `Tonni__Smtp__PickupDirectory` captura as mensagens em disco.

A gestão fica em `/climatizacao/api/v1/contratos/{contrato}/renovacoes/{renovação}/assinatura`. O `POST` recebe `signer`, `email` e `expiresOn` e retorna o link. A API e a página exigem Operações, Financeiro e perfil administrador. A página pública `/climatizacao/assinar-renovacao` verifica o código antes de consultar ou aceitar o PDF. O código vale por 15 minutos, aceita até cinco tentativas por pedido e só pode ser solicitado uma vez por minuto, até dez vezes por convite. A comprovação temporária vale 30 minutos. Monitore a fila `clima.renovacao_codigo` e use o mesmo transporte de e-mail dos demais fluxos do segmento.

A versão 36 de Climatização cria `climatizacao_atendimento_clima_qr` e `climatizacao_atendimento_clima_solicitacao` no `tonni_core`. A conta web precisa de `SELECT, INSERT, UPDATE` nas duas tabelas. Aplique a migração e as concessões antes de iniciar a nova web. Preserve as duas tabelas e o diretório `Tonni__KeyDirectory` no backup. A chave pública segue no fragmento da URL e o banco guarda o resumo criptográfico e uma cópia protegida para reimpressão. O formulário usa `Tonni__PublicOrigin`, envia os dados por POST e mostra o protocolo. A auditoria registra emissão, suspensão, recebimento, consultas protegidas e decisões. A conversão em ordem e o registro da decisão fazem parte da mesma transação.

Configure `Tonni__PublicOrigin` com a origem HTTPS usada para entregar os links. A rota `/climatizacao/documentos-cliente` recebe a chave no corpo após o navegador ler o fragmento do endereço e limita consultas por IP. Preserve as políticas HTTP de cache, indexação e origem da navegação no proxy. Mantenha os corpos das requisições e respostas dessa rota fora dos logs. A auditoria registra consulta e download pelo identificador do link. Os arquivos compartilham o mesmo limite de 8 MB no portal.

<a id="leitura-local-de-materiais-em-climatizacao"></a>

Para habilitar foto, PDF e áudio, crie um ambiente Python isolado no host de Climatização e instale os pacotes fixados em `infra/climatizacao-leitura/requirements.txt`. Configure `Tonni__ImportacaoClima__Python` com o caminho absoluto do interpretador. Para áudio, prepare localmente um modelo Whisper multilíngue em formato CTranslate2, como `Systran/faster-whisper-tiny`, e indique o diretório absoluto em `Tonni__ImportacaoClima__ModeloAudio`. O script segue no pacote publicado e lê os arquivos localmente. A importação de texto e planilha fica disponível pela aplicação .NET. [RapidOCR](https://github.com/RapidAI/RapidOCR) · [faster-whisper](https://github.com/SYSTRAN/faster-whisper) · [pypdfium2](https://github.com/pypdfium2-team/pypdfium2)

A versão 17 de Segurança Eletrônica cria `seguranca_orcamento_tecnico`, `seguranca_orcamento_tecnico_equipamento` e `seguranca_orcamento_tecnico_evento`. O provisionador aplica as concessões da conta web para editar a carteira, atualizar vínculos de equipamento e incluir o histórico. A chave da unidade vincula empresa, filial e cliente. Aplique a migração antes de usar o novo código que consulta a origem na ficha da ordem.

A versão 18 de Segurança Eletrônica cria `seguranca_contrato_manutencao`, `seguranca_contrato_manutencao_evento` e `seguranca_contrato_manutencao_plano`. A conta web precisa de `SELECT, INSERT, UPDATE` na carteira e `SELECT, INSERT` no histórico e nos vínculos de planos. Aplique a migração antes de iniciar a instância. Na atualização de uma base existente, confira os orçamentos, os planos, as visitas e as ordens anteriores.

A versão 19 de Segurança Eletrônica cria `seguranca_conta_receber`, `seguranca_conta_receber_parcela`, `seguranca_conta_receber_baixa` e `seguranca_recebivel_origem`. O provisionador inclui o índice composto do histórico da ordem antes das tabelas financeiras e concede os acessos à conta web. A atualização partiu da versão 4 em `tonni_core` e preservou os totais das tabelas anteriores verificadas.

A versão 26 de Extintores acrescenta `extintores_rota_coleta` e `extintores_rota_coleta_parada` no `tonni_core`. A conta web precisa de leitura, inserção e atualização da rota e de leitura, inserção, atualização e exclusão das paradas para editar a programação. O processamento das rotas ocorre nas transações das páginas e da API.

A versão 27 de Extintores cria `extintores_balcao_venda` e `extintores_balcao_venda_item`. A migração cria uma chave de escopo no movimento de material e vincula a saída e o retorno de cada produto da venda ao lote da filial. A conta web recebe `SELECT, INSERT, UPDATE` na venda e `SELECT, INSERT, UPDATE, DELETE` nos itens para editar rascunhos. O fluxo de caixa e o fechamento mensal consultam as confirmações e os estornos dessas vendas.

A versão 28 de Extintores cria `extintores_fiscal_rascunho` e `extintores_fiscal_tentativa` com chaves de empresa e filial para venda ou cobrança. A conta web recebe `SELECT, INSERT, UPDATE` em rascunhos e `SELECT, INSERT` nas tentativas. Uma venda pode ter uma prévia de cada tipo por ambiente. Cada cobrança tem uma prévia de serviço por ambiente. A tentativa guarda os dados usados no momento da simulação.

A versão 29 de Extintores cria `extintores_orcamento_oficina` e `extintores_orcamento_oficina_item` no `tonni_core`. Ela vincula cada revisão à ordem, à filial e ao evento que aplica o orçamento. As linhas da oficina apontam para a inspeção do extintor. A conta web recebe `SELECT, INSERT, UPDATE` nos orçamentos e `SELECT, INSERT, DELETE` nos itens para editar rascunhos. A coluna `requires_workshop_quote` começa desativada nas ordens existentes. Novas ordens exigem o aceite antes da manutenção. Aplique a migração e as concessões antes de publicar esta versão.

A versão 30 de Extintores cria `extintores_fiscal_emitente` e `extintores_nfse_envio`. O conector de NFS-e usa a venda de serviços confirmada ou a cobrança vinculada à ordem. A versão 31 cria `extintores_nfe_envio` para a NF-e dos produtos de uma venda confirmada. O rascunho preserva o rateio do desconto da venda mista.

A migração de Extintores 37 → 38 acrescenta a marca opcional em `extintores_material_oficina` e `extintores_inventario_oficina_item`. A tabela `extintores_inventario_oficina` preserva a categoria e a marca usadas no recorte. Aplique `--migrate` com `TONNI_PRODUCT=extintores` antes de subir a web. O estoque anterior e as contagens anteriores continuam com seus saldos e referências. A API de estoque aceita `marca` e lista opções em `/extintores/api/v1/estoque/marcas`. A prévia e a confirmação da contagem aceitam `category` e `brand`. Na edição pela API, envie `brand` vazio para retirar a marca de um lote.

A versão 20 de Água e Gás adiciona as tabelas `agua_e_gas_pedido_publico_link`, `agua_e_gas_pedido_publico_produto` e `agua_e_gas_pedido_publico_solicitacao`. Aplique a migração antes de subir a nova instância. A conta web precisa de `SELECT, INSERT, UPDATE` nos links e solicitações, e `SELECT, INSERT, DELETE` nos vínculos de produtos publicados. Configure a origem pública do segmento para que o endereço compartilhado e o QR apontem para a implantação correta.

No servidor web de Extintores, configure `Tonni__GoogleMapsRoutesKey` para habilitar o Google Maps em `/extintores/rota-coleta/planejamento`. Use uma chave do projeto Google Cloud com acesso às APIs Geocoding e Routes. O navegador recebe o estado da configuração. As chamadas do servidor enviam somente endereços e coordenadas necessários ao trajeto, com a chave em cabeçalho. Use a simulação local para testar sem credencial. Valide a integração com endereços autorizados antes de liberar o provedor. [Geocoding API](https://developers.google.com/maps/documentation/geocoding/geocoding) · [Routes API](https://developers.google.com/maps/documentation/routes/opt-way)

A versão 21 de Água e Gás adiciona `agua_e_gas_rota_entrega` e `agua_e_gas_rota_entrega_parada`. Conceda à conta web `SELECT, INSERT, UPDATE` na tabela de rotas e `SELECT, INSERT, UPDATE, DELETE` na tabela de paradas. Valide uma separação e um despacho no esquema de teste depois da migração. A sequência manual é registrada no próprio Tonni. A sugestão externa usa a credencial de roteirização do segmento.

A versão 30 de Água e Gás acrescenta o resultado da não entrega à tabela de paradas. Aplique `--migrate` com `TONNI_PRODUCT=agua-e-gas` antes de iniciar a web. `POST /agua-e-gas/api/v1/rotas/{id}/paradas/{parada}/nao-entregue` recebe `operation`, `routeVersion`, `orderVersion` e `reason`. A conta web usa as concessões já existentes. `GET /agua-e-gas/api/v1/rotas/tentativas/{parada}` consulta o pedido elegível para inclusão em outra rota, com perfil Administrador e escopo da filial.

A versão 22 de Água e Gás adiciona `agua_e_gas_rota_entrega_fechamento`. A conta web precisa de `SELECT, INSERT, UPDATE` na tabela. Depois da migração, confira uma rota concluída, registre uma revisão com data de conferência e valide o acesso a seus arquivos após a reabertura.

A versão 23 de Água e Gás acrescenta o controle de faturamento aos contratos de fornecimento e cria a tabela `agua_e_gas_contrato_fornecimento_cobranca`, com uma cobrança por competência. A migração preserva os contratos anteriores sem ativar a automação. As contas web e worker recebem acesso de consulta e inserção ao vínculo. A atualização do contrato pelo worker fica limitada a `billing_job_id`. Consulte as concessões do provisionador antes de subir o worker.

A fila `agua.faturar_contrato` verifica a filial, o responsável e a competência. Revise a situação exibida na ficha do contrato e o código de falha em `agua_e_gas_fila`. Depois de corrigir a causa, salve novamente o modo Automático com um administrador autorizado. Para suspender a geração, selecione Manual na ficha. A mudança de modo e o encerramento invalidam a tarefa anterior e preservam a cobrança já emitida.

A versão 24 de Água e Gás cria `agua_e_gas_fiscal_rascunho` e `agua_e_gas_fiscal_tentativa` e acrescenta a chave de escopo às vendas de balcão. A conta web recebe consulta, inserção e atualização dos rascunhos e consulta e inserção das tentativas. O histórico de simulação é gravado pela aplicação, com o vínculo à origem e à filial.

A versão 25 de Água e Gás cria `agua_e_gas_fiscal_emitente` e `agua_e_gas_nfse_envio`. A NFS-e usa a competência e o valor da cobrança do contrato. A versão 26 cria `agua_e_gas_nfe_envio`. A NF-e usa a venda confirmada ou os produtos e o frete da entrega registrada.

Na atualização de Integrações da empresa, a conta web precisa de `SELECT, INSERT, UPDATE` em `integracao`, `SELECT, INSERT` em `integracao_verificacao` e `SELECT` em `integracao_tentativa`. A conta do worker precisa de `SELECT` em `integracao`, `unidade`, `usuario` e `vinculo`, `SELECT, UPDATE` em `integracao_verificacao` e `INSERT` em `integracao_tentativa`. Aplique as concessões com o prefixo do próprio segmento e verifique o fluxo em `/{segmento}/integracoes`.

Escolha **Homologação** ou **Produção** para o ambiente de diagnóstico do worker. Forneça ao worker as variáveis de e-mail, mapas, eSocial ou armazenamento dos conectores usados na instância. Para arquivos, a conta de serviço precisa gravar, consultar e remover o objeto sintético no bucket privado. O histórico registra o ambiente, as tentativas e o resultado que de fato foi verificado.

### Histórico de instalações em Segurança Eletrônica

A versão 20 cria `seguranca_equipamento_instalado` e acrescenta o vínculo opcional com equipamento em ocorrência, visita e plano preventivo. Os registros anteriores continuam no recorte da instalação. As chaves compostas exigem a mesma empresa, filial, unidade e instalação. A conta web recebe `SELECT, INSERT, UPDATE` na nova tabela. O provisionador `--mysql-prepare` aplica essa concessão na instalação local. Em publicação, aplique `--migrate` para Segurança Eletrônica e conceda os privilégios à conta web antes de ativar a nova imagem.

### Consulta de clientes em Segurança Eletrônica

`GET /seguranca/api/v1/clientes` aceita `nome`, `cpf` e `cnpj`, além de `q`, `arquivados`, `page` e `size`. CPF e CNPJ aceitam prefixos numéricos com ou sem máscara e restringem o tipo do documento. Envie no máximo um campo de documento por consulta. O servidor aplica os filtros somente aos vínculos da empresa e da filial selecionadas e exige a permissão de Clientes. A resposta é a lista paginada de fichas. Cada ficha retornada pela lista ou por `GET /seguranca/api/v1/clientes/{id}` inclui `cities`, com objetos `city` e `state`. A consulta usa os endereços ativos do vínculo na filial, agrupa por município e UF e devolve uma lista vazia quando a filial só tem o endereço de referência ou tem apenas endereços arquivados.

### Campos da ficha principal em Segurança Eletrônica

A versão 30 acrescenta `security_trade_name` a `seguranca_cliente` e `security_phone`, `security_whatsapp` e `security_notes` a `seguranca_cliente_unidade`. As quatro colunas começam vazias. A conta web usa as concessões de leitura e gravação já existentes. As duas tabelas fazem parte do backup do segmento.

O cadastro e a edição aceitam `securityProfile` no objeto do cliente, com `tradeName`, `phone`, `whatsApp` e `notes`. Campos omitidos ou nulos preservam o valor existente. Uma string vazia limpa o campo. Um vínculo novo para um cliente existente conserva o nome fantasia da empresa. A lista devolve o nome fantasia quando preenchido e o detalhe devolve também os campos da filial. O WhatsApp é armazenado com país e DDD. Alterar o nome fantasia avança a versão da identidade na empresa. A edição também valida a versão local da ficha.

### Tipo de cliente em Segurança Eletrônica

A versão 32 acrescenta a coluna anulável `security_person_type` a `seguranca_cliente`. Ela começa vazia e o tipo dos clientes existentes é identificado pelo documento quando houver CPF ou CNPJ.

Nos cadastros e nas edições, `securityProfile.personType` aceita `fisica` ou `juridica`. No `PUT`, um valor omitido ou nulo conserva a classificação explícita e uma string vazia volta ao modo **Pelo documento**. A classificação explícita é gravada na empresa e segue a versão da identidade do cliente. No `POST`, um vínculo novo reutiliza a identidade existente e rejeita um tipo que entre em conflito com a ficha. O documento é opcional e, se preenchido, deve corresponder à classificação escolhida.

### Situação do cliente em Segurança Eletrônica

Os cadastros e as edições em `/seguranca/api/v1/clientes` aceitam `active` como booleano no objeto do cliente. Um vínculo novo começa ativo quando o campo vem omitido. Na edição, `true` ativa a ficha e `false` inativa, com as revisões do vínculo e da identidade. A edição antiga com o campo omitido mantém a situação e exige reativação antes de editar uma ficha inativa. Um novo POST para cliente já vinculado na mesma filial exige situação compatível. A escolha segue a coluna `active` no vínculo da filial e dispensa migração. A consulta de inativos usa `arquivados=true`.

### Endereço no cadastro inicial em Segurança Eletrônica

A versão 31 acrescenta `complement` a `seguranca_cliente_endereco`. A coluna usa as permissões existentes do diretório e passa a integrar o backup da tabela.

Em `POST /seguranca/api/v1/clientes`, `initialAddress` pode trazer `postalCode`, `street`, `number`, `complement`, `district`, `city` e `state`. Se for preenchido algum desses campos, a validação exige logradouro, número, cidade e UF. A gravação cria o endereço no vínculo do cliente na filial e usa a referência em texto enviada ou o logradouro e o número. Reenvios do mesmo endereço ativo reaproveitam o registro. Um endereço idêntico arquivado exige restauração no diretório. A edição posterior usa `/seguranca/api/v1/enderecos/{id}`, onde `complement` segue a regra de atualização dos campos opcionais. Envie uma string vazia para limpar o complemento.

### Importação de clientes em Segurança Eletrônica

A migração 29 cria `seguranca_importacao_clientes`, vinculada à empresa e à filial. Execute a migração e conceda `SELECT, INSERT` da tabela à conta web de Segurança Eletrônica. O provisionador local instala essa concessão. Inclua o histórico no backup do segmento. Locação conserva a sua tabela e as rotas de importação por CSV.

A API usa `/seguranca/api/v1/clientes/importar`. `GET /modelo/clientes` baixa o CSV e aceita `formato=xlsx`. Em `POST /previa/clientes`, envie uma planilha como arquivo de formulário. A prévia valida o cabeçalho, formato, duplicidade e dados por linha. `POST /confirmar` recebe `token` da prévia. A confirmação revalida autor, empresa, filial e versões e grava o lote em uma transação. Repetir a confirmação devolve o mesmo comprovante. Se os cadastros mudarem, faça outra prévia.

`GET /historico` lista os comprovantes da filial autorizada e `GET /historico/{id}` devolve as linhas e as fichas vinculadas. Quem tem perfil Técnico consulta os próprios lotes. O comprovante guarda resultados e identificadores. O arquivo recebido permanece fora do histórico.

### Ficha da empresa em Segurança Eletrônica

A migração 34 acrescenta `security_company_profile_json` a `seguranca_empresa`. O campo contém o contato e o endereço comerciais. A coluna é opcional para empresas anteriores à migração. `GET /seguranca/api/v1/empresa` inclui `securityProfile`, com `tradeName`, `email`, `mobile` e `address`. O endereço aceita `postalCode`, `street`, `number`, `district`, `city` e `state`. A ficha usa o controle de versão da empresa e registra consultas e edições na auditoria.

Em `PUT /seguranca/api/v1/empresa`, um perfil comercial enviado exige e-mail e celular válidos. Omitir `securityProfile` mantém o perfil anterior. A edição exige a concessão administrativa da matriz. O logotipo segue a configuração de aparência. A confirmação do e-mail de acesso usa a fila de identidade, a sessão, a senha atual e um link de uso único. Em Segurança Eletrônica, o reenvio para o endereço existente está disponível enquanto ele não tiver sido verificado.

### Agenda de visitas em Segurança Eletrônica

A migração 35 permite `NULL` em `seguranca_visita_agendada.technician_id` e nomeia a chave estrangeira `seguranca_visita_tecnico_fk`. O vínculo continua apontando para o usuário de Segurança Eletrônica e preserva a restrição de exclusão. A migração preserva os técnicos das visitas anteriores.

Em `GET /seguranca/api/v1/agenda`, use `inicio`, `fim`, `unidade`, `tecnico`, `plano`, `status`, `page` e `size`. O administrador pode usar `semTecnico=true` para listar as visitas sem atribuição. Combinar esse filtro com `tecnico` retorna HTTP 400. Técnico sem perfil administrativo recebe HTTP 403 para o filtro de visitas sem atribuição e consulta apenas as suas visitas. Os intervalos usam datas de São Paulo e incluem visitas que ocupam parte do período.

`POST /seguranca/api/v1/agenda` e `PUT /seguranca/api/v1/agenda/{id}` aceitam `technicianId: null` para uma visita avulsa que ainda aguarda atribuição. Visitas geradas por plano exigem responsável. `POST /seguranca/api/v1/agenda/{id}/ordem` exige técnico atribuído. A edição verifica a versão da visita e confere a disponibilidade do técnico ao atribuir ou reagendar.

### Carteira de técnicos em Segurança Eletrônica

A versão 33 acrescenta os campos anuláveis `security_technician_cpf_protected`, `security_technician_cpf_ending` e `security_technician_mobile` a `seguranca_vinculo`. Os dados pertencem ao vínculo da unidade. A chave de proteção da aplicação cifra o CPF com o escopo da empresa, da filial e do vínculo. A carteira e a API exibem apenas o CPF mascarado. A aplicação registra consultas e alterações na auditoria sem CPF ou telefone no conteúdo do evento. Preserve o chaveiro da aplicação junto com os backups que contêm os CPFs protegidos.

`GET /seguranca/api/v1/equipe/tecnicos` aceita `unidade`, `q`, `ativo`, `page` e `size`. O identificador no detalhe e na edição é o do vínculo. O `PUT /seguranca/api/v1/equipe/tecnicos/{id}` recebe `version`, `mobile`, `cpf` opcional e `clearCpf`. Celular vazio limpa o contato. CPF vazio conserva o valor. Use `clearCpf: true` para removê-lo. A alteração do acesso continua na API de vínculos. Convites usam o mesmo fluxo de ativação da equipe.

### Equipamentos no cadastro inicial de clientes em Segurança Eletrônica

O `POST /seguranca/api/v1/clientes/com-equipamentos` recebe `operationId`, `client` e uma lista `equipment` com um a dez itens. Cada item tem `asset` com os campos técnicos e a situação, `systemKind` e, opcionalmente, `address`. Omitir o endereço do item copia o endereço do cliente. O Tonni resolve unidade e sistema, por isso `siteId` e `systemId` devem ser omitidos. Pode ser informada a revisão `fieldConfigurationVersion` do equipamento. A filial exige permissões de Clientes e Operações.

O retorno contém `clientId` e `equipmentIds` na ordem enviada. O mesmo `operationId`, ator, empresa, filial e dados reaproveitam os identificadores gravados. Se os dados forem diferentes, o resultado é HTTP 409. Uma validação que falha desfaz os registros do envio. O cadastro usa o esquema existente.

### Campos do equipamento em Segurança Eletrônica

A migração 28 acrescenta colunas anuláveis em `seguranca_equipamento_instalado` e `address_details_json` em `seguranca_local_monitorado`. As contas locais mantêm as concessões de tabela. As fichas anteriores conservam seus valores e identificadores. A ficha do equipamento consulta o cliente e o endereço da unidade monitorada. `POST` e `PUT` de unidades aceitam `addressDetails` com CEP, logradouro, número, complemento, bairro, cidade e UF. CEP e número são necessários quando há detalhe. O endereço formatado permanece disponível em `address` para agendas e integrações.

`GET /seguranca/api/v1/equipamentos/campos` devolve a revisão e os campos exigidos no contexto atual. O administrador da empresa publica a lista com `PUT /seguranca/api/v1/configuracao/campos-equipamento` enviando `version` e `required`. A exigência vale nos cadastros e edições seguintes das filiais da empresa. A ficha registra a revisão aplicada à gravação. Para conferir uma revisão usada por um formulário ou cliente da API, mande `fieldConfigurationVersion` ao salvar.

A API de equipamentos aceita `specifications` com fabricante, marca, modelo, pontos ligados, tecnologia do CFTV, bateria, data de instalação, propriedade, local e descrição. Omitir `specifications` em uma edição conserva esses dados. A validação continua aplicando os campos requeridos e confere a relação entre instalação e garantia. O detalhe devolve os dados técnicos da ficha, o cliente e o endereço atual da instalação.

O `POST` e o `PUT` de equipamentos aceitam `active` como booleano. Um cadastro começa ativo quando o campo é omitido. O `PUT` com omissão conserva o estado e mantém a regra anterior que exige restaurar uma ficha inativa antes de editá-la. Enviar `active: false` permite salvar a ficha inativa. Enviar `active: true` para uma ficha inativa exige unidade e sistema ativos. Formulário e rota `/{id}/situacao` registram a mudança no mesmo histórico de auditoria. A alteração usa a coluna existente.

`GET /seguranca/api/v1/equipamentos` combina `q`, `cliente`, `unidade`, `sistema`, `situacao`, `page` e `size`. Use em `cliente` o identificador do vínculo do cliente na filial. A situação aceita `ativos`, `arquivados` ou `todos`. O padrão é `ativos`. A consulta anterior continua aceitando `arquivados=true` quando `situacao` está ausente. As opções e os resultados respeitam a empresa e a filial em uso. A lista de filtros também inclui instalações arquivadas para consultar seu histórico.

Em `/seguranca/equipamentos`, cadastre o equipamento na unidade e no sistema instalado. A série informada é única na filial. A ficha permite editar, arquivar, restaurar, consultar o histórico e abrir uma ocorrência, visita ou plano com o equipamento selecionado. Um plano com equipamento gera visitas ligadas à mesma ficha. Ao abrir a ordem pelo atendimento, a etapa de equipamentos recebe o nome e a série, ou o código Tonni quando a série está vazia. O histórico continua disponível depois do arquivamento. Para arquivar a instalação, arquive seus equipamentos ativos após tratar as pendências.

A API `/seguranca/api/v1/equipamentos` oferece lista, detalhe, criação, edição com versão e arquivamento ou restauração em `/{id}/situacao`. A lista aceita `q`, `unidade`, `sistema`, `arquivados`, `page` e `size`. Os formulários JSON de ocorrência, visita e plano aceitam `assetId`. No histórico, o filtro `equipamento` usa o identificador da ficha e reúne ocorrências e visitas por padrão.

Em `/seguranca/historico`, selecione a unidade, o sistema instalado, o tipo de evento e o período. O histórico mostra ocorrências e visitas de agenda, com vínculos ao registro e à ordem acessível. A programação usa o horário da visita. Os cancelamentos e as conclusões aparecem na data em que foram registrados.

Em `/seguranca/api/v1/historico`, envie `inicio`, `fim` e, quando necessário, `unidade`, `sistema`, `page` e `size`. O parâmetro `tipo` aceita `todos`, `ocorrencias` e `visitas`. A omissão mantém a resposta de ocorrências dos consumidores anteriores. Nas linhas de visita, `visitId` e `visitKind` identificam o registro de agenda. A consulta usa o fuso de Brasília e registra a leitura na auditoria da filial.

### Reabertura de ocorrências em Segurança Eletrônica

A versão 21 acrescenta `seguranca_ocorrencia_reabertura`. A conta web recebe `SELECT, INSERT` nessa tabela. Execute `--migrate` para o segmento e aplique as concessões antes de ativar a imagem. O provisionador `--mysql-prepare` também aplica a concessão para a conta web local.

Na ficha de uma ocorrência resolvida, o administrador da filial informa o motivo em **Reabrir ocorrência**. O atendimento volta a **Aberta** e mantém o código, a unidade, o equipamento e o responsável. O histórico guarda o motivo, o autor, a resolução anterior, o prazo anterior e o vínculo com a ordem encerrada quando existe. A cobrança continua vinculada à ordem original. Pela triagem, informe o novo prazo e encaminhe a ocorrência. Quando o atendimento anterior tinha ordem, conclua a nova ordem antes de resolver a ocorrência novamente.

O endpoint `POST /seguranca/api/v1/ocorrencias/{id}/reabrir` recebe `version` e `reason`. A repetição da mesma versão e motivo pelo mesmo administrador recupera o resultado da primeira solicitação. `GET /seguranca/api/v1/ocorrencias/{id}/historico` inclui os vínculos anteriores conforme as permissões do solicitante.

Em **Atendimento por unidade e técnico**, a coluna **Reabertas** conta as ocorrências distintas com reabertura no período, pelo responsável atual. Uma ocorrência aberta em período anterior pode aparecer somente nessa coluna. Os indicadores de abertura e resolução mantêm o recorte pela data original. A API em `/seguranca/api/v1/desempenho` e o CSV retornam o mesmo indicador.

### Entrega do relatório técnico de Segurança Eletrônica

A migração 22 inclui `seguranca_relatorio_visita_config`, `seguranca_relatorio_visita_entrega` e a chave composta que liga a entrega à emissão da ordem. A conta web precisa de leitura, inclusão e atualização na configuração, e de `SELECT, INSERT, UPDATE (revoked)` nas entregas. O worker precisa de `SELECT, UPDATE (sent)` nas entregas, leitura da configuração, empresa, ordem, cliente e contato da filial e dos metadados da emissão e de seu evento. O worker tem acesso para gravar auditoria. Use as concessões do provisionador `--mysql-prepare`. Inclua as duas tabelas, a fila, as emissões e o chaveiro do segmento nas cópias protegidas.

Configure `Tonni__PublicOrigin` com a origem HTTPS e compartilhe o chaveiro entre web e worker. Em desenvolvimento, `Tonni__Smtp__PickupDirectory` grava os e-mails em arquivo. Em homologação, configure o provedor SMTP da instância. Monitore a fila `seguranca.relatorio_enviar`. Antes de enviar, o worker confere autorização, revisão da política automática, destinatário e disponibilidade da ordem. A consulta pública de `/seguranca/receber-relatorio` limita tentativas por endereço IP e usa `Cache-Control: no-store`. Preserve essa diretiva no proxy e deixe corpos e cookies fora dos logs.

A API autenticada usa `/seguranca/api/v1/ordens/{id}/documentos/{documento}/entregas` para consultar e confirmar. Obtenha `confirmation` em `POST /previa` e reenvie a mesma operação na confirmação. O canal `Presencial` recebe `receivedBy`. O canal `E-mail` recebe `recipient` e `recipientVersion` da consulta. A revogação usa `POST /{entrega}/revogar` e a configuração da filial usa `GET` e `PUT /seguranca/api/v1/configuracao/entrega-relatorio`.

### Tempos de visita em Segurança Eletrônica

A configuração usa a revisão de fluxo da empresa. A instalação aproveita as tabelas atuais. As ordens anteriores continuam vinculadas à revisão registrada na abertura. Os minutos confirmados ficam nos valores do evento de checklist. A consulta de relatórios considera apenas o evento confirmado. Para a duração prevista, consulta a janela da visita agendada vinculada à ordem.

`GET /seguranca/api/v1/configuracao/tempos-visita` devolve `execution`, `travel` e `version`. Para publicar, envie as mesmas propriedades por `PUT`, com a revisão consultada. Cada opção aceita `desativado`, `opcional` ou `obrigatorio`. A configuração exige administração da empresa e Operações. O modo de campo revalida versão da ordem, atribuição e os valores `execucao_minutos` e `deslocamento_minutos`. Reenviar a mesma operação com tempos equivalentes devolve o resultado gravado. Informar outros tempos com a mesma operação gera conflito.

Na API de relatórios de ordens, `plannedMinutes`, `executionMinutes` e `travelMinutes` retornam nulo quando o tempo correspondente não foi registrado. `timing` reúne a quantidade de ordens com registro e a soma de minutos para cada tipo medido.

### Modelos de checklist por sistema em Segurança Eletrônica

A migração 24 acrescenta a coluna JSON anulável `definition` a `seguranca_checklist_revisao`. A coluna `questions` preserva os enunciados. A ausência de `definition` mantém o comportamento anterior de perguntas obrigatórias do tipo Sim, Não ou Não se aplica. As permissões da tabela continuam sendo consulta e inclusão pela web. A publicação aplica `--migrate` para Segurança Eletrônica antes de iniciar o aplicativo atualizado. O backup inclui as revisões e as visitas vinculadas.

`GET /seguranca/api/v1/checklists/{id}` apresenta `spec` com a descrição, as perguntas, os tipos, a obrigatoriedade e as opções. Use `?revisao=` com o número para consultar uma revisão anterior. `POST /seguranca/api/v1/checklists` e `PUT /seguranca/api/v1/checklists/{id}` aceitam `description` e `items` com `question`, `kind`, `required` e `options` para seleção. Os tipos são `answer`, `decimal`, `textarea` e `select`. O formato anterior, `questions` com uma pergunta por linha, continua aceito nos modelos do formato anterior. Uma atualização nesse formato preserva os tipos de um modelo já configurado quando os enunciados enviados coincidem. Para alterar esses enunciados, envie `items` completos. Alterações usam a versão atual da ficha do modelo.

As visitas preservam a definição escolhida na programação. A fila de campo conserva a revisão da visita e revalida as respostas quando a operação chega ao servidor. Durante uma reversão, use uma versão capaz de interpretar as revisões publicadas que estão em uso.

### Carteira de ordens em Segurança Eletrônica

`GET /seguranca/api/v1/ordens/carteira` exige Operações. Recebe `q`, `situacao`, `tipo`, `periodo`, `ordenar`, `page` e `size`. A resposta traz `rows`, `statusCounts` e `hasNext`. A consulta usa a filial autorizada do contexto. O técnico consulta somente ordens atribuídas a ele.

Em `periodo`, use `hoje` ou `semana`. A referência é o início da visita ativa, no horário de São Paulo, e a semana vai de segunda a domingo. Visitas canceladas ou ordens sem visita ficam disponíveis no recorte **Qualquer data**. A ordenação decrescente aceita `solicitacao`, `agendamento` e `numero`. Solicitação é a opção padrão. Registros sem a data escolhida aparecem após os preenchidos. O número usa a sequência da ordem.

As situações aceitas são `pendente`, `execucao`, `concluida` e `arquivada`. O termo de busca, o tipo e o período valem para os indicadores das ordens ativas. A situação selecionada recorta as linhas da tabela. A regra de situação considera arquivamento, encerramento, início registrado e avanço das etapas, conforme o relatório de ordens. A carteira usa o esquema 36 de Segurança Eletrônica no MySQL.

### Frota de Segurança Eletrônica

A migração 38 cria `seguranca_frota_veiculo`, `seguranca_frota_uso` e `seguranca_frota_registro`. O campo `security_fleet_enabled` em `seguranca_empresa` começa desativado. A conta web recebe consulta, inclusão e atualização nas três tabelas e acessa a configuração pela concessão de empresa já existente. Inclua as tabelas e a configuração no backup do segmento.

A administração da empresa com Operações publica a ativação em `/seguranca/frota`. Novos lançamentos exigem configuração ativa e uma assinatura aprovada na vigência do dia no horário de Brasília. O histórico permanece disponível pelas permissões da filial. Um uso aberto ainda pode ser encerrado e uma revisão já programada pode ser concluída. O administrador pode corrigir lançamentos pelo cancelamento auditado. O condutor pode operar seus próprios usos e vincular uma ordem atribuída a ele. Valores dependem da permissão Financeiro.

A API `/seguranca/api/v1/frota` oferece consulta e configuração em `/configuracao`, veículos em `/veiculos`, usos em `/usos` e serviços em `/registros`. Use `operationId` na criação e `version` na edição e nas transições. O detalhe `GET /{id}` filtra por `inicio` e `fim` e devolve distância encerrada, litros e custos permitidos. `GET /seguranca/api/v1/ordens/{id}/deslocamentos-frota` relaciona os usos à ordem. Os envios usam o token antifalsificação.

Datas de usos e leituras seguem a sequência do veículo. A filial registra uma saída aberta por veículo e condutor. O encerramento preserva as leituras e mostra a distância da ordem. Uma revisão fica sinalizada quando alcança a data ou a quilometragem programada. A conclusão conserva a programação e acrescenta a data, quilometragem e descrição reais. Cancelamentos deixam o histórico consultável e recalculam as leituras e os totais considerando os lançamentos válidos.

### PMOC nos planos de Segurança Eletrônica

A migração 39 acrescenta `security_pmoc_enabled` à tabela `seguranca_empresa` e cria `seguranca_pmoc_preventiva` e `seguranca_pmoc_preventiva_emissao`. A ativação começa desabilitada. Use `--migrate` com `TONNI_PRODUCT=seguranca` antes de atualizar a web. Inclua as duas tabelas no backup. A conta web recebe `SELECT, INSERT, UPDATE` nos dados técnicos e `SELECT, INSERT` nas emissões. O provisionador local aplica essas concessões.

A configuração usa `GET` e `PUT /seguranca/api/v1/configuracao/pmoc` com `enabled` e `version`. A API de cada plano parte de `/seguranca/api/v1/preventivas/{id}/pmoc`. `GET` consulta a ficha e o histórico com paginação por `p`. `PUT /dados` recebe `planVersion`, `version`, `responsible`, `registration`, `art`, `equipment` e `notes`. Use `version: 0` no primeiro cadastro. Cada equipamento usa `environment`, `identification`, `equipment` e `capacity` em BTU/h. Os envios exigem token antifalsificação.

`GET /previa` retorna as linhas conferidas e `confirmation`. Envie essa confirmação para `POST /emissoes`. Mudanças nos dados técnicos, no plano ou nos dados exibidos exigem outra prévia. O reenvio da mesma confirmação devolve a emissão anterior. O número segue a sequência da filial. `GET /emissoes/{emissao}/arquivo` exige acesso ao plano e Relatórios e registra a consulta à emissão. O PDF original permanece disponível após edição, arquivamento ou desativação da função. A ART é registrada como referência informada no plano.

### Localização nas fotos de Segurança Eletrônica

A página `/seguranca/configuracao/localizacao-fotos` e `GET` e `PUT /seguranca/api/v1/configuracao/localizacao-fotos` usam `enabled` e `version`. A configuração exige administração da empresa e acesso de Operações. Cada ordem conserva a revisão de abertura em `config_fluxo`. Com a configuração ativa, a etapa de campo indica `photoLocationEnabled` na fila e na ficha.

Os envios por `/seguranca/api/v1/ordens/{id}/eventos` e `/seguranca/api/v1/campo/{id}/sincronizar` aceitam `photoLocation` junto à foto principal em `evidence`. O objeto contém `latitude`, `longitude`, `recordedAt` no formato ISO 8601 e `accuracyMeters` opcional. A localização representa a posição informada pelo dispositivo ao acionar o controle. O servidor valida a revisão da ordem, a etapa, o acesso, as faixas de coordenadas e o horário. A foto em JPEG recebe coordenadas e data e hora de Brasília no canto inferior direito. O evento preserva a localização junto à evidência e à operação que a registrou. No reenvio, o servidor confere a localização e o conteúdo da foto. Aprovações carregam o mesmo arquivo carimbado até o histórico. Os eventos de auditoria identificam o registro e a consulta da evidência sem incluir as coordenadas.

Sirva a aplicação em HTTPS para permitir a solicitação de localização ao navegador. No modo de campo, o cache inclui o módulo de captura e a fila guarda a foto e a localização no contexto da ordem até a sincronização. A captura valida o retorno do dispositivo e o formulário permite salvar a foto sem localização. A estrutura usa o esquema 37 e os backups por segmento já incluem os registros de evidência.

### Plano e vigência de Segurança Eletrônica

A migração 37 cria `seguranca_assinatura_condicoes` e `seguranca_assinatura_solicitacao`. A conta web recebe `SELECT` nas condições e `SELECT, INSERT, UPDATE (status, cancelled_at, version)` nas solicitações. As condições guardam revisão, autor, datas e valores por empresa. Cada solicitação preserva os valores confirmados. Inclua as duas tabelas no backup do segmento.

O administrador da matriz com Financeiro abre `/seguranca/ajustes/meu-plano`. A API autenticada usa `/seguranca/api/v1/ajustes/meu-plano`. A consulta aceita `p` para o histórico. Os envios usam o token antifalsificação. `POST /previa` e `POST /solicitacoes` aceitam `period` como `mensal` ou `anual`, `extraTechnicians`, `termsVersion` e `operationId`. O servidor calcula o total e confere a revisão. O mesmo identificador com os mesmos campos recupera a solicitação original. `POST /solicitacoes/{id}/cancelar` aceita a `version` da solicitação pendente.

O faturamento Tonni executa `dotnet Tonni.Worker.dll --plano-seguranca` com `TONNI_SECURITY_PLAN_DATABASE`, `TONNI_SECURITY_PLAN_INPUT` e `TONNI_SECURITY_PLAN_OPERATOR`. Restrinja a conexão ao faturamento do segmento, com atualização das condições e dos campos de análise, e capacidade de bloquear a empresa. Use uma identidade individual de operador. O arquivo JSON contém `company` e `action`.

- `configurar` recebe `terms` com `version`, `trialStartsOn`, `trialEndsOn` e a oferta publicada em `offer`. Use `0` na primeira revisão. A oferta registra `name`, `includedTechnicians`, `maximumExtraTechnicians`, `monthlyPrice`, `monthlyExtraPrice`, `annualPrice` e `annualExtraPrice`. Os valores de cada modalidade cobrem o período inteiro. Use `null` em `offer` para retirar a oferta.
- `consultar` lista as últimas 50 solicitações da empresa, com identificador, situação, revisão e condições confirmadas.
- `revisar` recebe `requestId` e `decision` com `action` igual a `aprovar` ou `recusar`, `version` e `reason`. A aprovação também recebe `startsOn`. Registre a aprovação após conferir o aceite comercial. Para renovação, use uma data posterior à vigência vigente. A conta web pode solicitar e cancelar pedidos pendentes. A revisão comercial é feita pelo comando interno.

A publicação comercial depende dos preços aprovados e do processo de cobrança do segmento. O ambiente local valida os pedidos e as decisões com dados fictícios.

### Pesquisa de clientes na ordem de Segurança Eletrônica

`POST /seguranca/api/v1/ordens/clientes/pesquisar` aceita `q` de até 100 caracteres e `page` iniciada em 1. A consulta exige Operações na filial e o token do formulário. Ela retorna até 25 clientes ativos por página em `rows`, com `page` e `hasNext`. O nome, a razão social e o nome fantasia aceitam busca sem acento. Os caracteres `%` e `_` são tratados como texto da busca.

Com a permissão de Clientes, a pesquisa aceita CPF ou CNPJ com ou sem máscara, inclusive por prefixo, e cada resultado pode incluir `document`. O resultado contém `localId`, `name`, `tradeName` quando informado e `cities` com cidade e UF dos endereços ativos da própria filial. A associação da ordem usa o `localId` e passa pela validação de cliente e equipamento ao gravar. A consulta usa o esquema 36 de Segurança Eletrônica.

### Início da execução em Segurança Eletrônica

A migração 36 acrescenta a coluna anulável `security_execution_started_at` a `seguranca_ordem`. O campo registra o horário real do início e aparece como `order.securityExecutionStartedAt` na ficha. Na carteira e no relatório, aparece como `executionStartedAt`. Ordens anteriores conservam a situação derivada das etapas e começam com o campo vazio.

Em `POST /seguranca/api/v1/ordens`, `securityInitialStatus` aceita `pendente` ou `execucao`. Ao enviar esse campo, informe também `securityKind`. A abertura em execução exige um responsável habilitado na filial. No cadastro por um técnico, a ordem fica atribuída à própria conta. A API anterior permite omitir a situação inicial.

Em `POST /seguranca/api/v1/ordens/{id}/iniciar-execucao`, envie a `version` da ordem pendente. A atribuição e o acesso da filial são verificados no servidor. Uma revisão desatualizada de ordem pendente retorna HTTP 409. Repetir o início já registrado em ordem aberta devolve HTTP 204 e conserva o horário anterior. O servidor registra a ação `seguranca.ordem_iniciar_execucao` com o ator da operação.

A ficha, a agenda, a carteira, o relatório, o Excel e o PDF apresentam a situação pela mesma ordem operacional. O início registrado e o primeiro checklist aparecem em campos próprios. A referência `data=execucao` do relatório continua a consultar a data do primeiro checklist.

### Planejamento de ordens avulsas em Segurança Eletrônica

A migração 25 acrescenta `security_requested_at`, `security_estimated_minutes` e `security_internal_notes` à ordem e `direct_order` à visita agendada. Os registros anteriores mantêm sua origem e suas datas. A web grava a ordem e a visita na mesma transação e usa o mesmo bloqueio de filial e a mesma consulta de sobreposição da agenda. Inclua ordens, agenda e auditoria no mesmo backup do segmento.

Dentro de `POST /seguranca/api/v1/ordens` e `PUT /seguranca/api/v1/ordens/{id}`, `securityPlanning` recebe `requestedAt`, `estimatedMinutes` e `internalNotes`. Para agendar, acrescente `appointment` com `starts`, `siteId` e, quando aplicáveis, `systemId` e `checklistId`. Envie datas e horas em ISO local, como `2026-12-08T13:25`. São interpretadas no fuso `America/Sao_Paulo`. Para cancelar, envie `cancelAppointment` com a versão atual da ordem e os dados do planejamento que deseja conservar. Uma edição sem `securityPlanning` preserva esses campos.

O relatório de ordens aceita `data=solicitacao` e `data=agendamento`, além dos filtros anteriores. Esses recortes usam as datas registradas, e a agenda cancelada fica no histórico da visita. `requested`, `scheduled` e `plannedMinutes` são retornados na consulta. A estimativa sem visita aparece em `plannedMinutes`. Excel e PDF seguem o mesmo recorte e omitem as observações internas.

### Serviços e itens avulsos da ordem em Segurança Eletrônica

A migração 26 acrescenta a tabela `seguranca_servico_tecnico` e a coluna JSON anulável `security_content` à ordem. A tabela exige consulta, inclusão e atualização pela conta da web do segmento. O provisionamento local instala essa concessão. O backup inclui o catálogo e as ordens. A coluna vazia nos registros anteriores representa uma ordem sem seleção registrada.

`/seguranca/api/v1/servicos` lista serviços e aceita cadastro. `/{id}` consulta ou altera um serviço, e `POST /{id}/situacao` arquiva ou restaura com a versão da ficha. A consulta exige Operações na filial. Mudanças no catálogo exigem um administrador.

As APIs de abertura e edição da ordem aceitam `securityItems.services` com identificadores de serviços e `securityItems.checkItems` com `question` e `required`. Cada lista aceita até 20 entradas. Uma lista omitida conserva a seleção correspondente e uma lista vazia limpa essa seleção, quando editável. Serviços novos precisam estar ativos na filial da ordem. Serviços já selecionados preservam código, nome e descrição da ficha original. No modo de campo, o servidor revalida as respostas `avulso_1`, `avulso_2` e seguintes com a versão da ordem. Mudanças no checklist depois da confirmação são recusadas.

### Equipamentos vinculados à ordem em Segurança Eletrônica

A migração 27 cria `seguranca_ordem_equipamento`, com chaves compostas de empresa e filial para unidade, ordem e equipamento. Aplique `--migrate` ao segmento e conceda `SELECT, INSERT, UPDATE` na tabela à conta web. O provisionador local aplica a concessão. Inclua os vínculos no backup por segmento. A referência principal continua na ordem ou em sua origem.

`GET /seguranca/api/v1/configuracao/equipamentos` devolve `technicianChanges`, `servicesWithoutEquipment` e `version`. Envie a revisão consultada por `PUT` para publicar uma alteração. A omissão de `servicesWithoutEquipment` mantém o valor vigente. A configuração exige administração da empresa e Operações. As ordens usam a regra da revisão de abertura. Por padrão, o técnico pode editar a seleção nas ordens atribuídas durante a preparação e o segmento aceita serviços sem equipamento.

`POST /seguranca/api/v1/ordens` e `PUT /seguranca/api/v1/ordens/{id}` aceitam `securityAdditionalAssets` com até vinte identificadores distintos. O campo omitido conserva os equipamentos registrados. A lista vazia remove a seleção adicional antes da confirmação do checklist. A validação cruza empresa, filial, cliente e, quando aplicável, a unidade da visita ou da ocorrência. A ordem e a auditoria conservam as inclusões e remoções, bem como os dados da seleção. O campo `securityEquipment` no detalhe e `equipment` na fila de campo apresentam os equipamentos. No relatório, a mesma ordem pode ser contada em vários grupos de equipamentos, uma vez em cada grupo, e continua contando uma vez no total geral.

Quando a revisão exigir equipamento, o cadastro ou a edição de uma ordem com serviços deve conservar pelo menos um equipamento principal, adicional, de uma visita ativa ou ocorrência de origem, ou um sistema preservado no orçamento aprovado. A prévia e a conversão de um orçamento sem equipamento usam a configuração vigente para a nova ordem. A gravação revalida a regra na revisão que a ordem recebe.

Quando o atendimento tiver serviços e a revisão permitir a ausência de equipamento, a etapa `equipamentos` recebe `values.sem_equipamento` igual a `"true"` em lugar dos campos de código e tipo. Os campos personalizados e as aprovações da etapa continuam aplicáveis. A confirmação integra o histórico. O detalhe devolve `securityEquipment.serviceWithoutEquipment`, e a fila de campo devolve `equipment.serviceWithoutEquipment`. A regra usa as revisões de fluxo existentes no MySQL.

### Compartilhamento de certificados em Extintores

A versão 32 cria `extintores_certificado_link` e a chave composta da emissão por empresa, filial e ordem. Execute `--migrate` para Extintores e conceda `SELECT, INSERT, UPDATE` na tabela à conta web antes de publicar. O provisionador `--mysql-prepare` aplica a concessão local. Inclua a tabela, as emissões e o diretório de chaves de Extintores no backup protegido. A chave permite reabrir e imprimir o QR do link ativo depois de restaurar.

Configure `Tonni__PublicOrigin` com a origem HTTPS esperada pelo cliente. A consulta pública em `/extintores/consultar-certificado` usa limite por IP, recebe o código no corpo do formulário e manda o navegador descartar a resposta do cache. Preserve `Cache-Control: no-store` no proxy e deixe corpos e cookies fora dos logs. O download consulta novamente validade, revogação, filial, ordem e cliente. A consulta e o download são auditados por vínculo. A API autenticada fica em `/extintores/api/v1/certificados-cliente`.

A versão 33 acrescenta `extintores_certificado_envio` e a chave composta do link. Execute `--migrate` para Extintores e aplique as concessões do provisionador antes de iniciar a web e o worker. A conta web lê e inclui solicitações. O worker lê as solicitações e atualiza `sent`, lê o link e as colunas de identificação da ordem e da emissão, além dos dados do destinatário. A conta do worker consulta os metadados da emissão sem acesso ao conteúdo do PDF. O backup inclui os envios, a fila e as chaves de Extintores.

Configure o mesmo `Tonni__PublicOrigin` e diretório de chaves na web e no worker de Extintores. O SMTP do worker entrega uma mensagem de texto com um link e a data de validade. Em desenvolvimento, use uma origem local e `Tonni__Smtp__PickupDirectory` para capturar os e-mails em disco. A fila revalida o solicitante, o cliente, o destinatário, a situação da ordem, o código e a validade do acesso. A API de consulta e solicitação usa `/extintores/api/v1/certificados-cliente/{id}/envios`. O envio recebe `operation`, `version`, `recipient` e `recipientVersion`. Use o identificador e a versão do contato retornados pela consulta, inclusive para o e-mail principal. O reenvio com os mesmos dados e identificador de operação retorna a solicitação registrada. A auditoria registra consultas e envios pelo identificador do vínculo. O histórico mostra a data da solicitação, a situação e o horário do envio aceito pelo transporte.

A versão 34 acrescenta `channel` e `protected_phone` na tabela de envios e migra o histórico anterior como **E-mail**. A conta do worker precisa ler `phone` em `extintores_cliente_contato`. Aplique `--migrate` e a concessão do provisionador. O telefone selecionado permanece protegido pelas chaves de Extintores. O histórico mostra os quatro últimos dígitos.

A versão 35 cria `extintores_ficha_extintor`. Aplique a migração e conceda `SELECT, INSERT, UPDATE` para a conta web do segmento. A tabela usa o mesmo identificador do catálogo e vincula um cliente da mesma empresa e filial. Inclua a ficha e o catálogo no backup de Extintores. A API autenticada fica em `/extintores/api/v1/equipamentos` e usa a permissão de Operações na filial. A impressão da etiqueta usa o endereço configurado em `Tonni:PublicOrigin`.

A versão 36 acrescenta as colunas opcionais `fire_class` e `seal_number` à tabela de fichas. Na API, `fireClass` e `sealNumber` podem ser enviados no cadastro e na edição. A edição preserva o valor anterior quando o campo é omitido. Envie uma cadeia vazia para limpar o campo.

### Cobrança Pix em Extintores

A versão 37 cria `extintores_pix_configuracao` e `extintores_pix_cobranca`. A conta web de Extintores recebe `SELECT, INSERT, UPDATE` na configuração e `SELECT, INSERT` nas cobranças. Inclua as tabelas e o chaveiro de Extintores no backup protegido. A interface e a API autenticada ficam em `/extintores/contas-a-receber` e `/extintores/api/v1`. A autorização financeira e a associação à parcela são verificadas na filial em uso.

Em `Tonni:WorkshopCertificates:Branches:<filial sem hífens>`, defina `WhatsAppEnabled` na web e no worker. Configure `WhatsAppEndpoint` HTTPS e `WhatsAppToken` apenas no worker, usando o provedor autorizado da filial. O contrato envia POST JSON com `id`, `phone`, `subject` e `message`, credencial Bearer e `Idempotency-Key`. O provedor precisa deduplicar pelo identificador para aceitar retentativas. A resposta 2xx registra o aceite do transporte. A API de Extintores aceita `channel` igual a `WhatsApp` e usa `whatsAppRecipients` para identificar contato e versão. Quando `channel` é omitido, a API usa **E-mail**. HTTP em loopback está disponível em desenvolvimento para os testes do provedor.

### Usuários de Água e Gás

Em **Equipe e convites**, abra a aba de vínculos. Use a busca por nome, e-mail ou login, o campo específico de login e os filtros de filial, perfil e situação. O total conta os vínculos que correspondem ao recorte. Uma conta com acesso a duas filiais aparece nas duas, conforme as filiais autorizadas ao administrador.

Use **Convidar usuário** para iniciar o cadastro por e-mail. A unidade selecionada na lista é sugerida no convite. Em **Gerenciar acesso**, abra **Editar vínculo** para ajustar o perfil, as permissões ou a situação da filial. **Revisar alteração** apresenta o efeito proposto antes de salvar. O retorno à lista recupera a busca e os filtros.

A inativação retira o acesso à filial escolhida na próxima requisição. As demais filiais autorizadas continuam disponíveis. A reativação libera o vínculo com as permissões selecionadas. As alterações passam pela auditoria e usam a versão da ficha para detectar uma edição concorrente.

A lista paginada também está em `/agua-e-gas/api/v1/equipe/usuarios`. Aceita `unidade`, `q`, `login`, `perfil`, `ativo`, `page` e `size` e retorna o total e as linhas do mesmo recorte. A consulta exige autorização administrativa no segmento. Alterações de vínculo usam `PUT /agua-e-gas/api/v1/equipe/{id}`.

### Funcionários de Água e Gás

Abra **Funcionários** no menu ou em **Equipe e convites**. Cada ficha pertence à filial atual e tem código curto, nome, função, telefone, e-mail e situação. A busca aceita código, nome, função, telefone ou e-mail e exibe o total para o recorte de ativos ou inativos. A carteira oferece instruções em texto e leitura em voz alta quando disponível.

**Novo funcionário** e **Editar funcionário** usam o mesmo formulário. O CPF é opcional, tem os dígitos verificadores conferidos e é armazenado de forma cifrada. A ficha e a API apresentam os quatro últimos dígitos. O administrador com permissão Financeiro pode consultar e editar comissão de 0% a 100%, com até duas casas decimais.

A ficha permite selecionar uma conta já vinculada à filial ou abrir o formulário de convite com nome, e-mail e filial preenchidos. O aceite para a filial associa a conta à ficha. A situação da ficha e o acesso são controles independentes. Gerencie o perfil, as permissões e a situação do vínculo em **Equipe e convites**. As consultas, os vínculos, os convites e as alterações são registrados na auditoria.

A versão 36 cria `agua_e_gas_funcionario_entrega`. A API usa `/agua-e-gas/api/v1/funcionarios` e `/agua-e-gas/api/v1/funcionarios/usuarios-disponiveis`. A conta web recebe leitura, inserção e atualização na tabela. Inclua a tabela e as chaves de proteção do segmento na cópia de Água e Gás.

### Fornecedores de Água e Gás

Abra **Fornecedores** na filial atual. Busque por código, nome ou razão social, CPF ou CNPJ, telefone, WhatsApp ou ramo de atuação. A carteira exibe o total do recorte e permite alternar entre ativos e arquivados. A ficha apresenta o código curto e abre as compras vinculadas.

**Novo fornecedor** e **Editar** usam o mesmo formulário. O nome é obrigatório. CPF ou CNPJ, telefone, WhatsApp e ramo de atuação são opcionais. O documento aceita máscara e valida os dígitos do CPF, do CNPJ numérico e do CNPJ alfanumérico. Para o WhatsApp, informe o DDD ou o código do país. [Manual de cálculo do CNPJ da Receita Federal](https://www.gov.br/receitafederal/pt-br/centrais-de-conteudo/publicacoes/documentos-tecnicos/cnpj)

No formulário da compra, **Cadastrar fornecedor** abre a mesma ficha, restaura os dados digitados ao voltar e seleciona o novo fornecedor. As compras já registradas mantêm o vínculo e o nome gravado. Receba ou cancele as compras pendentes antes de arquivar o fornecedor. A restauração mantém seu código e seu histórico.

A API usa `/agua-e-gas/api/v1/compras/fornecedores`. As consultas exigem acesso a Operação e Financeiro na filial. A edição exige a autorização administrativa de compras. O PUT preserva os novos campos omitidos e aceita uma string vazia para limpar uma informação opcional. Consultas e alterações ficam na auditoria sem registrar valores de CPF, CNPJ ou WhatsApp nos eventos.

A revisão 35 acrescenta o número de registro e as três colunas opcionais à tabela `agua_e_gas_fornecedor_entrega`. Os fornecedores preexistentes passam a ter códigos únicos no segmento. Os vínculos por empresa e filial com compras e contas a pagar continuam na mesma tabela e nas mesmas chaves. Aplique `--migrate` para Água e Gás e inclua a atualização no backup do segmento.

### Ficha de produto em Água e Gás

A versão 27 acrescenta `agua_e_gas_perfil_produto_entrega` ao banco `tonni_core`. A nova tabela referencia o mesmo identificador de estoque, com chave composta por empresa e filial. Aplique a migração de Água e Gás e conceda `SELECT, INSERT, UPDATE` à conta web do segmento. Inclua a tabela na cópia de segurança e na restauração de Água e Gás.

### Configurações comerciais e orçamentos de Água e Gás

Abra **Configurações comerciais** com um vínculo de administrador e permissão Financeiro. Cada filial define os dados bancários para depósito, a validade padrão do orçamento de 1 a 365 dias, o e-mail para resposta, o WhatsApp interno e a mensagem do recibo. Pix e régua de cobrança continuam acessíveis pelo mesmo formulário conforme as permissões da filial.

Em **Contratos de fornecimento**, salve ou edite o contrato pelo formulário de rascunho. A seção **Orçamentos de fornecimento** mostra a data sugerida e o e-mail da filial. Confirme a validade e selecione **Emitir orçamento em PDF**. Cada revisão conserva os termos, os valores, a validade e o e-mail usados na emissão. O arquivo permanece disponível depois de editar ou ativar o contrato. Alterações concorrentes no rascunho ou nas preferências pedem nova conferência. O reenvio da mesma emissão recupera o PDF já registrado. O e-mail indica o canal de resposta ao destinatário do documento. O aplicativo entrega o PDF para download.

Em **Contas a receber**, o depósito aparece enquanto houver saldo em aberto. Novas baixas, recebimentos confirmados na entrega e vendas de balcão guardam o rodapé vigente na data do lançamento. A reimpressão usa a mensagem gravada no registro. O histórico da régua oferece o WhatsApp interno ao administrador autorizado quando o recorte contém falhas. Os avisos automáticos continuam usando o canal da régua e os contatos do cliente.

A API usa `/agua-e-gas/api/v1/configuracao/comercial` e `/agua-e-gas/api/v1/contratos/{id}/orcamentos`. A revisão 33 acrescenta as preferências na tabela da filial, o rodapé nas vendas e baixas e a tabela `agua_e_gas_contrato_fornecimento_orcamento`. A conta web recebe leitura e inserção na tabela de orçamentos. Inclua a tabela no backup de Água e Gás.

### Tutorial e ajuda no Suporte Técnico de Água e Gás

No topo ou no menu, abra **Suporte Técnico**. O botão **Tutorial (PDF)** aparece no modal e na lista **Chamados de suporte**. O guia percorre a preparação da filial, os pedidos, a separação e a rota, a entrega, os vasilhames, a conciliação e o atendimento de suporte.

Na lista, busque por assunto ou protocolo e escolha a situação. O total e a paginação acompanham o recorte. O administrador autorizado acompanha os chamados da filial atual e o técnico consulta os próprios registros. A conversa mostra o histórico e mantém os anexos vinculados à mensagem. Use **Ajuda desta tela** para ler as orientações da lista ou da conversa. **Ouvir ajuda** lê as instruções em português quando o navegador oferece uma voz disponível.

A rota `/agua-e-gas/chamados/tutorial.pdf` exige a permissão **Suporte Técnico**, assim como a lista, e entrega `tutorial-tonni-agua-e-gas.pdf`. O arquivo é gerado pelo aplicativo com a identidade e as instruções do segmento. A alteração usa as tabelas de suporte existentes.

### Meus dados e logotipo dos PDFs em Água e Gás

Abra **Meus dados** no menu para conferir o usuário, a empresa, a filial atual, o perfil, a situação e o número de acessos registrados. **Meu perfil** abre a edição dos dados pessoais. **Segurança da conta** abre a consulta de sessões.

O administrador da matriz pode enviar um PNG ou JPG de até 2 MB, conferir a prévia e substituir ou retirar o logotipo. As filiais da mesma empresa usam a marca de documentos vigente quando confirmam a operação. A configuração de aparência da interface tem seu próprio logotipo.

A marca é aplicada aos orçamentos emitidos, recibos de venda e de recebimento, pedidos concluídos, comprovantes de entrega, contratos, termos de comodato e fechamentos por rota ou competência. Os orçamentos e os documentos de etapa arquivam os bytes emitidos. Os demais usam a revisão da marca registrada na operação. A substituição ou retirada vale para as próximas confirmações. Os registros anteriores à adoção do logotipo continuam com a apresentação original. O arquivo ativo e as ações de edição exigem autenticação no segmento. As alterações ficam na auditoria.

A API usa `/agua-e-gas/api/v1/conta/meus-dados` e `/agua-e-gas/api/v1/conta/meus-dados/logotipo`. A revisão 34 acrescenta `agua_e_gas_marca_documento_revisao` e os vínculos de origem por empresa. Inclua a tabela no backup do segmento. A web recebe leitura e inserção nas revisões, além da leitura das colunas de conta, ação e resultado em `agua_e_gas_auditoria_acesso` para o próprio contador. O worker recebe leitura das revisões.

### Cobrança Pix em Água e Gás

A versão 28 cria `agua_e_gas_pix_configuracao` e `agua_e_gas_pix_cobranca`. A conta web recebe `SELECT, INSERT, UPDATE` na configuração e `SELECT, INSERT` nas cobranças. Inclua as tabelas e o diretório de chaves do segmento no backup protegido. A chave Pix cadastrada e o código completo são cifrados com o chaveiro da aplicação. O GET e o PUT em `/agua-e-gas/api/v1/pix/configuracao` consultam e atualizam a configuração da filial. O GET e o POST em `/agua-e-gas/api/v1/contas-a-receber/{id}/pix` usam a autorização financeira do administrador. A emissão usa o saldo e as versões conferidas, com o registro do recebimento na baixa habitual.

### Régua de cobrança em Extintores e Água e Gás

As versões 39 de Extintores e 31 de Água e Gás criam `regua_receber` e `regua_receber_envio` sob os prefixos dos dois segmentos. Aplique `--migrate` para cada produto. Inclua as tabelas, `conta_receber_parcela` e `fila` na cópia do segmento. A web lê e grava configurações e consulta o histórico. O worker lê regras e os campos de parcela necessários, insere tarefas e avisos e atualiza o resultado. O provisionador limita as concessões por tabela e coluna.

Configure a web e o worker em `Tonni:ReceivableReminders:Branches:<UUID da filial sem hífens>`. Para e-mail, habilite `EmailEnabled` na filial e configure `Tonni:Smtp`. Em desenvolvimento, o SMTP aceita `PickupDirectory` para captura local. Para WhatsApp, forneça `WhatsAppEndpoint` HTTPS e `WhatsAppToken` pela configuração protegida. O provedor recebe o identificador do aviso como `Idempotency-Key` e deve deduplicar retentativas. O e-mail usa um `Message-ID` estável por aviso. A resposta do transporte indica aceite para envio. Monitore `recebivel.regua_planejar` e `recebivel.regua_enviar` na fila.

O planejamento ocorre uma vez por dia e versão, no horário da filial. Se a ativação ocorrer após o horário, a primeira execução é imediata. Se houver interrupção entre dias, o processamento retoma pela data corrente. Cada parcela e vencimento tem um aviso por prazo configurado. O worker revalida a permissão do responsável, a revisão da regra, a data, o saldo e o contato antes de enviar. Avisos programados para data anterior são encerrados com motivo ao serem processados. A homologação dos transportes externos depende da filial piloto.

Em `/{segmento}/api/v1/contas-a-receber/regua`, o GET retorna as opções de canal e o PUT salva `enabled`, `channel`, `time`, `offsets` e `version`. O POST em `/previa` recebe os mesmos campos. O GET em `/historico` aceita `cobranca`, `situacao` e `p`. Financeiro permite consultar. Configuração e prévia exigem também Clientes e o perfil Administrador.

### Relatórios gerenciais de Extintores

Os relatórios usam as tabelas de Extintores. O GET em `/extintores/api/v1/relatorios/curva-abc` aceita `inicio`, `fim`, `q`, `classe`, `p` e `formato`. O GET em `/extintores/api/v1/relatorios/dre` aceita `modo=mensal` com `ano` ou `modo=periodo` com `inicio` e `fim`. Use `formato=csv|pdf` para exportar. A consulta sem formato retorna JSON. O CSV da Curva ABC inclui todos os produtos do recorte pesquisado, com os mesmos percentuais calculados para a filial.

A competência é a data de confirmação ou estorno de balcão, de emissão do título ativo, do lançamento avulso ou do registro da baixa na oficina. O desconto de produtos usa o mesmo rateio entre produtos e serviços da preparação fiscal. As compras de estoque registradas em contas a pagar aparecem separadamente. As baixas de venda, serviço e selo formam o custo dos materiais do resultado. O estorno de venda desconta o custo da baixa correspondente. O DRE mostra o número de saídas e estornos com custo em aberto. As consultas e exportações ficam na auditoria financeira da filial.

### Valoração de estoque em Extintores

A versão 40 acrescenta `stock_value` em `extintores_material_oficina` e `unit_cost` e `cost_amount` em `extintores_material_oficina_movimento`. Aplique `--migrate` para Extintores. As concessões existentes de leitura e gravação cobrem essas colunas. Inclua as duas tabelas na mesma cópia de segurança do segmento. Os registros antigos começam com custo em aberto.

Em `/extintores/api/v1/estoque`, `unitCost` é opcional no cadastro e na edição e atribui custo ao saldo positivo. Em `/extintores/api/v1/compras/{id}/recebimentos` e na prévia correspondente, informe `items[].unitCost` junto ao código e à quantidade recebida. Os valores usam até quatro casas decimais. O mesmo identificador de recebimento é repetível com os mesmos dados e recusa outro valor de custo. As consultas de valor da ficha e do histórico exigem Operações e Financeiro. Cadastro de custos exige Administrador.

O custo médio por lote é calculado pelo valor total dividido pelo saldo. Cada saída leva sua parcela do valor, com arredondamento em centavos, e a baixa que zera o saldo absorve eventual resíduo. O estorno recupera os centavos da saída original. O Tonni usa a média ponderada como critério gerencial do estoque. [CPC 16 (R1), critérios de valoração e reconhecimento](https://conteudo.cvm.gov.br/export/sites/cvm/legislacao/resolucoes/anexos/001/resol099.pdf)

### Configurações comerciais de Extintores

A versão 41 acrescenta `workshop_quote_validity_days` e `workshop_receipt_footer` em `extintores_unidade` e `receipt_footer` em `extintores_balcao_venda`. Aplique `--migrate` para Extintores antes de publicar a web. As concessões existentes cobrem as colunas novas. Inclua as duas tabelas na cópia do segmento. Os orçamentos anteriores conservam a data gravada e as vendas anteriores seguem com o rodapé em branco.

O GET em `/extintores/api/v1/configuracao/comercial` retorna `validityDays`, `receiptFooter` e `version`. A configuração exige Administrador com Operações e Financeiro na filial atual. Use a versão da consulta para o PUT e envie `receiptFooter: null` para apagar a mensagem. A alteração gera auditoria. O POST de orçamento com `validUntil` ausente sugere e grava a data conforme a filial. O PUT de orçamento exige a data. O reenvio do mesmo POST mantém a validade original. A confirmação de balcão e a gravação da mensagem ocorrem na mesma transação da venda.

A versão 42 acrescenta `workshop_bank_deposit`, `workshop_notice_whats_app` e `workshop_quote_email` em `extintores_unidade` e `contact_email` em `extintores_orcamento_oficina`. A API retorna também `contacts.bankDeposit`, `contacts.noticeWhatsApp` e `contacts.quoteEmail`. No PUT, omitir `contacts` preserva os três campos e enviar `contacts: {}` limpa a configuração. Consultas e alterações são auditadas.

O detalhe financeiro retorna `bankDeposit` para a filial autorizada enquanto houver parcela em aberto. A ficha de orçamento e seu PDF usam `contactEmail` capturado ao criar a revisão. O GET de histórico da régua retorna `failureContact` quando o recorte inclui uma falha e o administrador tem Operações, Financeiro e Clientes. A tela prepara a conversa com o responsável no WhatsApp. O acionamento manual reaproveita o histórico existente, com e-mail e WhatsApp da régua seguindo a configuração própria dos clientes.

### Catálogo de serviços de Extintores

A versão 43 cria `extintores_servico_catalogo_oficina` e acrescenta a referência e os dados históricos do serviço aos itens de orçamento e balcão. Aplique `--migrate` para Extintores. A conta web precisa de `SELECT, INSERT, UPDATE` na tabela nova. `--mysql-prepare` concede esses acessos no ambiente local. Inclua a tabela e os itens vinculados no mesmo conjunto de restauração.

A carteira fica em `/extintores/servicos`. A lista filtra por nome, tipo, código ou situação. A criação e a edição usam o mesmo formulário. Operações ou Financeiro permite consultar a ficha na filial. Valor padrão, classificação e alíquota exigem Financeiro. A alteração exige também Administrador. O código de tributação nacional aceita seis dígitos. A alíquota opcional exige código e fica entre 0 e 100, com até duas casas decimais. [Portal Nacional da NFS-e](https://www.gov.br/nfse/pt-br/perguntas-frequentes/teste-do-perguntas)

Use `catalogServiceId` no item do orçamento ou do balcão para sugerir descrição e valor. No orçamento, o serviço precisa ser compatível com o resultado da inspeção do extintor. No balcão, cada item seleciona um produto ou um serviço. A descrição e o valor podem ser ajustados na transação. Alterar ou inativar um serviço preserva os valores e a referência fiscal gravados nas transações anteriores. A referência fiscal do catálogo serve à consulta histórica. A emissão continua seguindo os dados fiscais do documento.

### Preços de produtos de Extintores

A migração 44 acrescenta `sale_price` e `purchase_price` em `extintores_material_oficina`. Os lotes anteriores começam com os preços em branco. As concessões de tabela existentes cobrem as novas colunas.

Em **Controle de estoque**, Operações consulta a carteira da filial. Financeiro exibe os preços. Administradores com as duas permissões podem gravá-los no formulário de cadastro e edição. O preço de venda aceita até duas casas decimais e fica disponível para peças e consumíveis. O preço de compra aceita até quatro casas. Na API de estoque, `prices.salePrice` e `prices.purchasePrice` são opcionais. Omitir `prices` preserva os dados atuais. Enviar `prices: {}` limpa os dois valores.

O balcão aplica o preço padrão ao criar um item com o valor em branco. Ao editar um rascunho, o item mantém o valor já gravado para o mesmo produto. Para usar outro valor, informe-o no item. O recebimento de compras sugere o preço cadastrado para os lotes pendentes. A prévia mostra o custo informado e a confirmação grava esse custo no histórico. Alterar a referência do lote deixa os registros anteriores com seus valores originais.

### NF-e recebidas em Extintores

A migração 45 cria `extintores_nfe_importacao_oficina`. A conta web precisa de `SELECT, INSERT, UPDATE` nessa tabela. `--mysql-prepare` aplica as concessões locais. Inclua importações, compras, unidades e usuários na mesma cópia do segmento. A tabela mantém o XML original e os dados da conferência.

Em **Documentos fiscais**, abra **Importações de NF-e** e envie o XML processado de até 500 kB. A entrada aceita `nfeProc` de NF-e modelo 55 no leiaute 4.00, com CNPJs numéricos, chave íntegra e protocolo informado no arquivo. A assinatura é conferida localmente e o destinatário deve corresponder ao CNPJ fiscal da filial. A conferência local verifica o conteúdo do XML. A situação fiscal atual e a cadeia de confiança dependem de validação externa. [Manual da NF-e, arquivo de distribuição](https://moc.sped.fazenda.pr.gov.br/NFe_NFCe/NFe_NFCe/VisaoGeral.html)

A API recebe `multipart/form-data` com `arquivo` no POST de `/extintores/api/v1/fiscal/importacoes`. O GET da lista aceita `q`, `situacao`, `ambiente`, `origem=Manual`, `inicio`, `fim` e `p`. Use o PUT da ficha com `version`, `purchaseId` e `note` para salvar a conferência. A compra, quando informada, precisa pertencer ao emitente e à mesma filial. Para alterar o fornecedor da compra ou o documento do fornecedor, retire antes o vínculo na conferência. XMLs de homologação podem ser conferidos. O vínculo é reservado a documentos do ambiente de produção. O download devolve os bytes originais. A movimentação de estoque continua na confirmação do recebimento da compra. A distribuição automática de documentos e a manifestação do destinatário pela SEFAZ seguem pendentes.

### Transportadoras e rotas de Extintores

A migração 46 cria `extintores_transportadora_oficina` e adiciona referência, nome e telefone da transportadora em `extintores_rota_coleta`. As rotas anteriores continuam disponíveis com o vínculo em branco. A conta web precisa de `SELECT, INSERT, UPDATE` na tabela nova. `--mysql-prepare` aplica as concessões locais. Restaure transportadoras e rotas no mesmo conjunto da filial.

Em **Transportadoras**, o usuário com Operações consulta os cadastros da filial e abre as rotas vinculadas. O administrador usa o mesmo formulário para criar e editar. Cadastros inativos ficam fora das novas seleções. Se uma rota programada estiver vinculada a uma transportadora que foi inativada, a equipe precisa reativá-la, retirar o vínculo ou selecionar outra antes do despacho.

O despacho grava o nome e o telefone vigentes. A ficha da rota e as etapas de coleta e entrega exibem esses dados. A atualização do cadastro preserva o contato das rotas já despachadas. Na API de rotas, omitir `transport` preserva o vínculo atual. Enviar `transport: {carrierId: null}` remove o vínculo da rota programada. A listagem aceita `transportadora` com o identificador da ficha para consultar as rotas associadas.

### Despesas avulsas e recorrentes em Extintores

A versão 47 cria `extintores_despesa_recorrente_oficina`, acrescenta categoria e vínculo de recorrência às contas a pagar e garante um lançamento por vencimento. `--mysql-prepare` concede à web acesso de cadastro e ao worker acesso de geração, com `SELECT` no fornecedor, `SELECT, INSERT` na conta a pagar, `INSERT` na parcela e na fila, e atualização de `job_id` e `version` no plano. Inclua despesas, parcelas e fila na mesma cópia da filial.

Em **Despesas → Lançamentos**, use descrição, categoria e período de emissão. **Nova despesa** abre o formulário de contas a pagar com categoria. Contas avulsas anteriores permanecem na carteira, identificadas como **Sem categoria** quando aplicável. Compras continuam na carteira de contas a pagar.

Em **Recorrentes**, informe fornecedor, categoria, valor, frequência, primeiro vencimento e fim da vigência opcional. Nos meses que não têm o dia escolhido, o vencimento cai no último dia do mês. A emissão gera uma conta no vencimento ou depois. A opção de geração automática agenda a fila, que revalida o vínculo financeiro do administrador responsável e o fornecedor. Inativar o plano interrompe as novas emissões e preserva as contas. Depois do primeiro lançamento, a frequência e o primeiro vencimento ficam fixos para manter a sequência. Alterações de valor, categoria ou fornecedor valem para os próximos lançamentos.

O `POST /extintores/api/v1/despesas/recorrentes/{id}/gerar` recebe `version` e `due` e devolve a conta já existente quando o vencimento foi processado. A conta recorrente preserva os dados emitidos. Pagamento, estorno e cancelamento usam as ações existentes de contas a pagar. O DRE inclui a despesa emitida e o caixa registra somente os pagamentos e estornos registrados.

### Assistências a fazer em Extintores

Em **Relatórios → Assistências a fazer**, consulte os extintores ativos vinculados a clientes ativos. O período inicial inclui os vencidos e os próximos 30 dias. A data vem do primeiro compromisso de recarga em aberto, do plano ativo ou do prazo de revisão, nessa ordem. O vínculo com o cliente atual precisa coincidir para que o agendamento ou o plano conte para o relatório.

A API `GET /extintores/api/v1/relatorios/assistencias` aceita `filial`, `q`, `inicio`, `fim`, `situacao` e `p`. O período é inclusivo e `situacao` aceita `todas`, `vencidas`, `hoje` e `a-vencer`. Envie `formato=csv` ou `formato=pdf` para exportar o mesmo recorte sem paginação. Telefones e cidade vêm dos contatos ativos e do primeiro endereço ativo com cidade, em ordem pelo nome do endereço. Esses campos seguem a permissão de Clientes da filial selecionada.

### Ativos de clientes em Extintores

Abra **Relatórios → Ativos de clientes** ou use **Ativos deste cliente** nas fichas do cliente e do extintor. O relatório usa o vínculo atual da ficha técnica. O período inclusivo consulta datas de recebimento na oficina para o cliente atual. Com datas preenchidas, a coluna de última entrada considera apenas as entradas do período. A situação de guarda considera as entradas visíveis em aberto. A consulta sem período inclui fichas sem recebimento para o administrador.

Os telefones e o endereço são da filial selecionada. O relatório usa o primeiro endereço ativo com cidade em ordem de nome e, se faltar, usa o endereço de referência da ficha. A permissão de Clientes controla esses dados. O técnico consulta ativos com recebimento em ordens atribuídas a ele.

A API `GET /extintores/api/v1/relatorios/ativos-de-clientes` aceita `filial`, `cliente`, `q`, `inicio`, `fim`, `situacao` e `p`. Use `situacao=todos`, `ativos`, `oficina` ou `arquivados`. Envie `formato=pdf` ou `formato=csv` para exportar o recorte inteiro.

### Minha assinatura de Água e Gás

O administrador da matriz com permissão Financeiro entra por **Minha assinatura** no menu ou na Visão geral. Consulte ofertas publicadas, compare os recursos, confira preço e vencimento e emita a fatura. A vigência começa após a confirmação do recebimento. A página exibe a mensalidade, a forma de confirmação, os períodos pagos e o histórico. A empresa pode cancelar uma fatura pendente ou agendar o fim da assinatura após os períodos pagos. Durante a vigência, o administrador pode retirar esse cancelamento. A autorização das rotinas operacionais segue as permissões da empresa e da filial.

A revisão 38 do `tonni_core` cria `agua_e_gas_assinatura_tonni_oferta` e `agua_e_gas_assinatura_tonni_fatura`. A aplicação consulta ofertas, emite faturas e atualiza cancelamentos com concessões por coluna. Use uma conta separada para publicar ofertas e confirmar pagamentos. Inclua as tabelas e o chaveiro de Água e Gás no backup do segmento.

O faturamento usa `dotnet Tonni.Worker.dll --plano-agua-e-gas` com `TONNI_WATER_PLAN_DATABASE`, `TONNI_WATER_PLAN_INPUT` e, para confirmação ou cancelamento em conferência, `TONNI_WATER_PLAN_OPERATOR`. O arquivo JSON aceita as ações abaixo.

| Ação | Campos |
|---|---|
| `listar-ofertas` | `action` |
| `publicar-oferta` | `offer` com `code`, `name`, `description`, `features`, `amount`, `published` e `version` |
| `listar-faturas` | `company` |
| `confirmar-pagamento` | `company`, `invoiceId` e `payment` com `reference`, `amount`, `paidOn` e `version` |
| `listar-conferencia-pix` | `company` opcional |
| `cancelar-fatura-em-conferencia` | `company`, `invoiceId` e `version` |

Use versão zero para ofertas novas e a versão atual para revisar uma oferta. Confirme o valor integral após conciliar o recebimento. Repetir a confirmação com a mesma referência, valor e data devolve a confirmação registrada. As ofertas comerciais devem ser cadastradas pelo faturamento.

Configure o código Pix em `Tonni:WaterPlan:Pix`. A conciliação opcional usa `Tonni:WaterPlan:PixReconciliation`, uma conexão de faturamento separada e o mesmo chaveiro da web no worker. Valide com as credenciais bancárias de homologação antes de habilitar o serviço. A API autenticada fica em `/agua-e-gas/api/v1/administracao/assinatura`.

### Visão geral de Água e Gás

A página inicial mostra os indicadores da filial em uso e organiza os atalhos de entregas, cadastros, financeiro e suporte de acordo com as permissões. **Rotas de entrega do dia** abre a carteira com a data de Brasília selecionada. Use **Custo e margem da rota** para simular o custo do percurso com os dados informados.

O gráfico de **Cobranças e recebimentos** mostra seis competências, até a data exibida. As cobranças são os títulos vigentes da filial, agrupados por emissão. Os recebimentos consideram baixas, vendas à vista no balcão e estornos na data de cada movimento. Uma venda a prazo entra como cobrança e só entra nos recebimentos quando houver baixa. Abra **Valores por mês** para consultar a tabela do gráfico.

O resumo financeiro traz recebimentos líquidos, contas a pagar em aberto, resultado e margem de caixa, recebimento médio e variação. O resultado usa entradas menos saídas no mês atual. A margem divide esse resultado pelas entradas. O recebimento médio divide o recebido líquido pela quantidade de entradas positivas de recebimento e venda à vista. A variação compara o recebido líquido com o mesmo intervalo do mês anterior e exige uma base anterior positiva.

Na **Situação dos clientes**, **Em espera** identifica os clientes ativos com pelo menos uma entrega pendente nas ordens visíveis. Uma entrega registrada e confirmada encerra a espera, mesmo que a cobrança ainda esteja em andamento. O total conta as fichas da filial. **Entregas pendentes** abre a agenda com o filtro da origem. O técnico só consulta as ordens atribuídas.

O painel exige Clientes para a carteira e exige Financeiro e Relatórios para os indicadores financeiros. O endpoint `GET /agua-e-gas/api/v1/painel` devolve os mesmos dados autorizados. Use `entregaPendente=true` na agenda ou em `GET /agua-e-gas/api/v1/ordens/agenda` para consultar o recorte. As consultas ao painel entram na auditoria.

### Resultado das vendas de Água e Gás

Abra **Resultado das vendas** pelo painel ou pelo menu **Relatórios**. Escolha um período de até 366 dias na filial atual. O painel mostra os valores do mês até a data exibida. O relatório reconhece as entregas na confirmação e as vendas de balcão no registro, mesmo a prazo. O estorno de balcão entra pela data do estorno, com valor e custo da venda original. Cada linha abre a ordem, a venda ou o lançamento de origem.

O custo usa a média ponderada móvel de cada produto na filial. A entrega usa o custo da separação e reconhece somente as unidades entregues. O excedente volta ao estoque pelo custo separado. Uma baixa lançada retroativamente aparece na data informada e usa o custo do momento em que o estoque foi ajustado. O lucro bruto é a receita de vendas menos o custo das mercadorias. O resultado gerencial soma também as receitas avulsas e subtrai despesas registradas e baixas de estoque. Títulos vinculados às vendas e contas a pagar vinculadas às compras ficam fora dessa soma para evitar dupla contagem. [CPC 16 (R1), itens 25, 27 e 34](https://conteudo.cvm.gov.br/export/sites/cvm/menu/regulados/normascontabeis/cpc/CPC_16_R1_rev_13.pdf)

Em **Estoque → Custos de entrada**, use o filtro **Apenas entradas sem custo**. Abra a ficha e informe o custo total e a justificativa da entrada. Informe zero somente quando esse for o valor real. Compras com valor já informado usam o valor do recebimento. A correção versionada recalcula os períodos que dependem daquele custo. Sem custo conhecido em uma venda, o relatório deixa o lucro e a margem em aberto. Uma baixa sem custo também impede calcular o resultado gerencial.

A consulta do resultado exige **Financeiro** e **Relatórios**. Registrar ou corrigir custos exige um administrador com **Financeiro** e **Operações**. As consultas e alterações ficam na auditoria. A API usa `GET /agua-e-gas/api/v1/relatorios/resultado-vendas`, com `inicio` e `fim`, e `GET /agua-e-gas/api/v1/estoque/custos`. A ficha usa `GET` e `PUT` em `/agua-e-gas/api/v1/estoque/custos/{id}`.

### Relatórios de Água e Gás

Em **Relatórios**, o resumo financeiro da filial atual apresenta recebimentos líquidos acumulados até a data exibida, saldos em aberto e saldo de caixa. Os recebimentos incluem baixas, vendas à vista no balcão e os estornos correspondentes. Os saldos em aberto consideram parcelas vigentes ainda não quitadas. Os indicadores consolidados da empresa continuam disponíveis na área de relatórios.

Os seis relatórios da filial abrem em páginas próprias. Use **Contas a receber em aberto** e **Contas a pagar em aberto** para consultar cliente ou fornecedor, parcela, vencimento, valor baixado e saldo. Use **Recebimentos realizados** para conferir valores recebidos e estornados por data do movimento. O **Fluxo de caixa** mostra o saldo inicial e final da filial, as entradas e saídas do recorte e o saldo de cada movimento. **Agenda e ordens de serviço** lista ordens e compromissos, com acesso ao registro de origem. **Relação de clientes** consulta os clientes ativos e seus contatos na filial selecionada.

Na consulta, **Imprimir** abre o recorte completo em uma prévia sem paginação e **Baixar PDF** gera o arquivo com os mesmos filtros e totais. Para exportar mais de 10.000 registros, refine a busca ou o período. A consulta exige Relatórios em conjunto com Financeiro, Operações ou Clientes, conforme a origem. A agenda do técnico inclui apenas ordens atribuídas a ele. Consultas, impressão e PDF passam pela auditoria.

A API autenticada `/agua-e-gas/api/v1/relatorios/distribuicao` lista os relatórios disponíveis e abre o resumo em `/resumo`. Os relatórios usam `/{tipo}` com `q`, `inicio`, `fim`, `p` e `formato=pdf`. O período dos títulos considera vencimento, o da agenda considera agendamento e o do caixa considera a data dos movimentos. As rotas usam as tabelas existentes no `tonni_core`.

### Agenda e ordens de serviço de Água e Gás

Abra **Agenda e ordens de serviço** no menu do segmento. A lista mostra código, assunto, cliente, agendamento no horário de Brasília, prazo e situação. Use a busca e os filtros de período, situação e arquivamento. O total corresponde às ordens autorizadas na filial. O técnico vê as ordens atribuídas a ele.

**Nova ordem** e **Editar** usam o mesmo formulário. Preencha data e hora para agendar. Para retirar o agendamento, deixe os dois campos vazios e salve. O prazo permanece na ficha. A ordem fica **A agendar**, **Agendada**, **Em execução** a partir da primeira etapa registrada ou **Concluída** ao finalizar. A ficha permite arquivar ou restaurar conforme as regras e permissões da ordem. Agendamentos e alterações entram na auditoria.

Use **Anexos** para abrir a carteira vinculada à ordem e **PDF da OS** para baixar a ficha operacional. **Enviar OS** oferece e-mail e WhatsApp conforme a configuração da filial e registra o histórico do envio. Após o registro de entrega, os usuários autorizados podem abrir **Preparar documento fiscal**. A origem do pedido segue o fluxo fiscal vigente para mercadorias. A cobrança de serviços elegíveis segue o fluxo de NFS-e que corresponde à sua origem.

A API `GET /agua-e-gas/api/v1/ordens/agenda` aceita `q`, `inicio`, `fim`, `situacao`, `arquivados` e `p`. O período usa datas inclusivas em Brasília. O PDF autorizado está em `GET /agua-e-gas/api/v1/ordens/{id}/ficha-os`. Ao cadastrar ou editar pela API de ordens, envie `waterAppointment` com `day` e `time`. A edição preserva o agendamento se o objeto for omitido e limpa o agendamento quando os dois valores do objeto são nulos.

A versão 37 acrescenta `water_scheduled_at` em `agua_e_gas_ordem` e `order_id` em `agua_e_gas_documento_envio`. A chave estrangeira do envio confere ordem, empresa e filial. A restrição de origem exige exatamente uma referência entre ordem, comodato e contrato. Ordens anteriores permanecem com seus prazos e sem horário de agendamento.

### Envio de ordens, termos e contratos em Água e Gás

A versão 29 cria `agua_e_gas_documento_envio`. Execute `--migrate` para Água e Gás. A conta web recebe `SELECT, INSERT, UPDATE (revoked)` e a conta do worker recebe `SELECT, UPDATE (sent)` na tabela. O worker também precisa de `SELECT` em `agua_e_gas_vasilhame_comodato` e `agua_e_gas_cliente_contato`, além das permissões existentes em contratos, filiais, clientes, vínculos, auditoria e fila. O provisionador `--mysql-prepare` aplica as concessões locais. Inclua envios, fila e chaveiro do segmento nas cópias protegidas.

Configure `Tonni__PublicOrigin` com a origem HTTPS usada pelo cliente e compartilhe o diretório de chaves entre web e worker do segmento. Configure o SMTP do worker. Em desenvolvimento, `Tonni__Smtp__PickupDirectory` grava o e-mail em arquivo. Habilite `Tonni__WaterDocuments__Branches__<filial sem hífens>__WhatsAppEnabled` na web e no worker por filial. Configure `WhatsAppEndpoint` e `WhatsAppToken` na mesma seção somente no worker. O provedor recebe POST JSON com `id`, `phone`, `subject` e `message`, autenticação Bearer e `Idempotency-Key`. A resposta 2xx indica que o transporte aceitou a mensagem. O provedor deve deduplicar as retentativas pelo identificador.

A consulta administrativa usa `/agua-e-gas/api/v1/documentos/envios/{tipo}/{id}`, com `tipo` igual a `ordem`, `comodato` ou `contrato`. Envie `operation`, `version`, `recipient`, `recipientVersion` e `channel` para enfileirar na mesma rota. Use os dados retornados na consulta e o canal `E-mail` ou `WhatsApp`. A revogação usa `POST /{envio}/revogar` após o identificador do documento. Monitore a fila `agua.documento_enviar`. Alterações na revisão ou no contato antes do envio encerram a solicitação desatualizada. Perda de autorização impede o envio.

O link expira sete dias após a solicitação. O endereço em `/agua-e-gas/receber-documento` recebe o código pelo formulário e aplica limite por IP. Preserve `Cache-Control: no-store` no proxy e deixe corpos e cookies fora dos logs. A homologação de SMTP e WhatsApp com os provedores do piloto segue pendente.

### Envio ao contador em Água e Gás

O envio fiscal reaproveita `agua_e_gas_fila` e as concessões existentes. Web e worker usam o mesmo chaveiro para ler a solicitação protegida. Configure o SMTP do worker. Em desenvolvimento, `Tonni__Smtp__PickupDirectory` grava o e-mail e o ZIP em arquivo para conferência local. Em homologação, monitore `agua.fiscal_contador` e valide o servidor de e-mail do piloto com destinatário autorizado.

`POST /agua-e-gas/api/v1/fiscal/enviar-contador/previa` recebe `recipient`, `environment`, `format` e `document` ou o período `from` e `to`. A confirmação em `POST /agua-e-gas/api/v1/fiscal/enviar-contador` recebe `confirmation`. Repetir a confirmação devolve o mesmo identificador. A consulta GET retorna o histórico da filial com destinatários mascarados. O worker valida a autorização do solicitante e as revisões. O histórico distingue a espera, as tentativas e o aceite pelo servidor de e-mail.

### NFS-e em Climatização, Extintores e Água e Gás

A migração MySQL 27 de Climatização inclui emitente, rascunho fiscal, tentativas de simulação e envios. Em Extintores e Água e Gás, as novas tabelas reaproveitam os rascunhos e as tentativas existentes. Use `--mysql-prepare` para aplicar esquema e permissões. Reinicie a web e os workers dos segmentos atualizados. Em `/{segmento}/fiscal/emitente`, o administrador com Operações e Financeiro cadastra os dados fiscais da filial. O código e a discriminação do serviço podem ser acrescentados a um rascunho existente na página de edição.

Para o piloto de Produção Restrita, configure `Tonni__Nfse__HabilitarProducaoRestrita=true` na web e no worker. Extraia o pacote oficial com as dependências do leiaute e aponte `Tonni__Nfse__DpsXsd` para o caminho absoluto do XSD da DPS. No provedor de segredos, configure `Tonni__Nfse__Credenciais__<empresaId>__<filialId>__Certificado` com o caminho do A1 e `Tonni__Nfse__Credenciais__<empresaId>__<filialId>__Senha` com a senha. Use os identificadores com hífens, acesso ao arquivo restrito às contas de serviço e a credencial autorizada para a filial. [Esquemas da Produção Restrita](https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/producao-restrita)

A migração 36 → 37 de Climatização cria `climatizacao_nfse_configuracao` e `climatizacao_nfse_serie`. Inclua as duas tabelas na cópia do segmento. A conta web usa `SELECT, INSERT, UPDATE` nas duas. O worker lê a configuração para revalidar a prévia na fila. Ao atualizar a web, publique o worker correspondente. A configuração se vincula ao CNPJ e ao município do emitente. A API administrativa `/climatizacao/api/v1/fiscal/configuracao` retorna os padrões, a série, o histórico local e o próximo número sugerido. A atualização exige as versões da configuração e do emitente. Um último número externo omitido preserva o histórico registrado para a série selecionada.

As filas `clima.nfse`, `oficina.nfse` e `agua.nfse` revalidam autorização, emitente e origem antes do envio. A validação da DPS confere a competência, o CPF ou CNPJ do tomador, o valor bruto e o desconto incondicional que consta na prévia. Se o resultado ficar em verificação, consulte pelo identificador da DPS na ficha antes de qualquer nova tentativa. No piloto, valide a adesão do município ao emissor nacional, o certificado, a tributação, a aceitação, a rejeição e o XML retornado. Produção fica disponível para preparação interna. [Ambientes e APIs da NFS-e](https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/apis-prod-restrita-e-producao)

### Quadro de ordens de Extintores

Em **Quadro de ordens**, a visão **Oficina** usa recebimentos, lotes e etapas concluídas para classificar as ordens em Recebimento, Em manutenção ou recarga, Pronto e Entregue. Abra o cartão para registrar a etapa com suas validações. Quem tem Financeiro pode consultar o valor da ordem e o principal em aberto dos títulos ativos das ordens filtradas.

Em **Agendamento**, selecione o técnico e o período pelo prazo da ordem. O filtro inicial cobre 15 dias antes e depois da data atual. O quadro apresenta A fazer, Tentando agendar, Agendado e Concluído. O compromisso ativo tem prioridade sobre a tentativa, e a ordem encerrada vai para Concluído. Use **Tentativas de agendamento** para registrar canal, resultado e observação. O histórico registra data, hora e autor. **Planejar dia** abre o planejamento de rotas. O compromisso e seu cancelamento são feitos pela agenda da ordem.

Operações libera a consulta na filial. Técnicos veem as próprias ordens atribuídas. O perfil Administrador pode registrar tentativas e acessar o planejamento. A migração 51 cria `extintores_tentativa_agenda_oficina` no `tonni_core`. A API fica em `/extintores/api/v1/ordens/quadro` e `/extintores/api/v1/ordens/{id}/tentativas-agenda`.

### Ordem de serviço na agenda de Extintores

Abra **Agenda de coletas e serviços** e filtre por período, técnico, situação ou código da ordem. Na lista ou na ficha de um compromisso ligado à OS, baixe o PDF com cliente, serviço, horário e técnico. O link **Enviar OS ou confirmar horário** mostra os contatos cadastrados. Administradores com Operações e Clientes podem solicitar o envio do PDF por e-mail e acompanhar o histórico. O operador revisa o texto e confirma o envio da mensagem de horário no WhatsApp.

O worker verifica a filial, a permissão do autor, as revisões do cliente, do contato, da ordem e do compromisso antes de enviar o PDF armazenado. Mudanças nesses dados encerram a solicitação anterior. O atalho **Preparar NFS-e** aparece no compromisso concluído com cobrança fiscal elegível para o administrador com Operações e Financeiro. O atalho abre o emissor existente com a origem preenchida.

A migração 53 cria `extintores_agenda_os_envio` no `tonni_core`. O envio usa a fila `oficina.agenda_enviar_os` e o SMTP transacional do segmento. A API fica em `/extintores/api/v1/agenda/{id}/documento`.

### Agendamentos de visitas em Extintores

Na agenda, abra **Agendamentos de visitas**. Cadastre título, início, fim e técnico. Use a mesma ficha ao editar. Na seção **Adicionar visitas**, selecione compromissos pendentes da mesma filial, do técnico e do período do grupo. Cada visita pode integrar um grupo. Antes de trocar o técnico de uma visita ou mudar sua data para fora do período, retire-a do grupo. Há até 100 visitas por grupo, com limite de 366 dias para o período.

Na ficha do compromisso, use **Registrar confirmação do cliente** após receber a resposta. O detalhe do grupo mantém as visitas canceladas para consulta e conta no resumo as visitas ativas, confirmadas e concluídas. Alterar dia, horário, duração ou técnico abre uma nova confirmação. A auditoria guarda o autor das alterações. Arquivar preserva os vínculos, e restaurar reabre o grupo para alterações.

A migração 54 cria `extintores_grupo_agenda_oficina` e `extintores_visita_agenda_oficina` no `tonni_core`. Inclua as duas tabelas na cópia de segurança do segmento. A conta web recebe `SELECT, INSERT, UPDATE`. As rotas ficam em `/extintores/api/v1/agenda/grupos` e `POST /extintores/api/v1/agenda/{id}/confirmacao`. A confirmação recebe `appointmentVersion`, `confirmationVersion` e `confirmed`.

### Painel principal de Extintores

Em **Visão geral**, a carteira mostra os clientes da filial atual. **Em espera** conta uma vez cada cliente ativo com tentativa aberta em ordem visível sem agendamento válido. O técnico vê a espera nas ordens que lhe foram atribuídas. Clientes arquivados aparecem como inativos.

Com **Relatórios** e **Financeiro**, consulte o gráfico de seis meses. As cobranças seguem a data de emissão dos títulos válidos. Os recebimentos líquidos somam baixas e vendas de balcão e deduzem seus estornos na data de cada movimento. O recebimento médio divide o líquido do mês pela quantidade de baixas positivas e vendas confirmadas. A variação compara até o mesmo dia do mês anterior, ou até o fim daquele mês se ele tiver menos dias.

O saldo a pagar inclui parcelas vencidas e a vencer até o fim do mês, com abatimento dos pagamentos registrados. O resultado e a margem seguem o DRE gerencial e suas permissões. A falta de custo de material aparece como informação sobre a apuração. Use **Valores por mês** para conferir os números do gráfico. Os atalhos respeitam o acesso de cada usuário. A API da filial está em `/extintores/api/v1/painel`.

### Análise por período de Extintores

Na **Visão geral**, use **Análise por período** para selecionar até 366 dias consecutivos, com as duas datas incluídas. O mês atual é o padrão. Em **Primeiros passos**, o administrador acompanha a configuração fiscal da filial, o primeiro cliente ativo, o primeiro produto ou serviço e a primeira ordem ou venda válida. A seção pode ser recolhida.

**Receitas de caixa** somam baixas, vendas de balcão e entradas avulsas, abatidos os estornos comerciais. **Gastos de caixa** somam pagamentos e saídas avulsas, abatidos os estornos de pagamentos. O resultado é a diferença. **Faturamento total** soma vendas de balcão líquidas de estornos e cobranças válidas pela data de emissão, com as cobranças vinculadas a ordens agrupadas em **Serviços em OS**. Formas de pagamento consideram os recebimentos comerciais e seus estornos.

O ranking de produtos usa as vendas de balcão confirmadas, o rateio de descontos e as devoluções da Curva ABC. Os clientes são classificados pelos recebimentos comerciais líquidos positivos. A retenção divide os clientes que tiveram saldo positivo nos dois intervalos por aqueles com saldo positivo no intervalo anterior de igual duração. Vendas avulsas sem cliente identificado participam do caixa e do faturamento. A carteira de clientes usa somente os recebimentos vinculados a fichas.

**Ordens de serviço por situação** mostra a situação atual das ordens abertas no intervalo. **Assistências previstas** conta os extintores da lista de assistências com prazo a partir de hoje dentro do intervalo selecionado. Seu atalho abre o relatório com as datas correspondentes.

A seleção vale para a filial atual. Valores exigem **Relatórios** e **Financeiro**. O ranking e a retenção de clientes também exigem **Clientes**. A visão de produtos segue a autorização da Curva ABC. A API aceita `GET /extintores/api/v1/painel?inicio=AAAA-MM-DD&fim=AAAA-MM-DD` e mantém os campos do resumo mensal.

### Tutorial e ajuda no Suporte Técnico de Extintores

Abra **Suporte Técnico** e escolha **Ver chamados**. Use a busca por assunto ou protocolo e o filtro de situação. A lista informa o total do recorte e mostra um trecho da última mensagem de cada chamado visível. O técnico consulta seus próprios chamados e o administrador consulta os da filial atual. A conversa conserva o histórico completo.

Use **Tutorial (PDF)** na lista ou no modal de abertura para baixar o guia. Na lista e na conversa, abra **Ajuda desta tela** para ler as orientações. **Ouvir ajuda** usa a leitura em voz alta disponível no navegador e lê somente as instruções de uso. A API de resumo está em `/extintores/api/v1/chamados/resumo` e aceita `q`, `status`, `page` e `size`.

### Meus dados e logotipo dos PDFs em Extintores

Abra **Meus dados** para consultar a empresa, a filial, o perfil, a situação da operação e os acessos registrados para seu usuário em Extintores. Use **Meu perfil** para editar os dados pessoais e **Segurança da conta** para consultar as sessões.

Com vínculo administrativo na matriz, envie um PNG ou JPG de até 2 MB em **Logotipo dos documentos**. A imagem é verificada, normalizada e compartilhada apenas pelas filiais da empresa. Use **Retirar logotipo** para que os próximos PDFs sejam gerados sem a imagem. A marca é aplicada a orçamentos, recibos, ordens de serviço, certificados e fechamentos mensais. Os PDFs arquivados e os anexos já enfileirados preservam a versão original.

A migração 58 cria `extintores_marca_documentos_oficina` no banco `tonni_core`. Inclua essa tabela no backup do segmento. A API autenticada está em `/extintores/api/v1/conta/meus-dados`. O envio e a retirada informam a versão em `/logotipo?version=...`. A imagem de prévia exige acesso à empresa e a mesma versão da ficha.

### Orçamentos e vendas de Extintores

Em **Orçamentos e aprovações**, filtre pelas datas de criação e validade. Use **Mais filtros** para selecionar situação, cidade ou ordenação. Quantidade, total e valor médio consideram todas as páginas do recorte, incluindo as revisões que atendem aos filtros. A cidade vem do endereço registrado na ordem quando disponível. A alternativa é o primeiro endereço ativo da ficha do cliente na filial, em ordem de nome.

**Novo orçamento** permite selecionar uma ordem na etapa de orçamento com inspeção confirmada. Ordens com lote rastreado exigem que ele esteja montado e que todos os extintores estejam inspecionados. Se a última revisão estiver em andamento ou aprovada, abra o orçamento na lista. Se estiver recusada, a ordem volta à seleção para criar uma revisão. Cadastro e edição usam o mesmo formulário. Ao sair da ficha ou do formulário, a lista recupera os filtros usados.

Em **Frente de caixa**, use o período de criação para localizar rascunhos e o período de venda para localizar registros que passaram pela confirmação. Uma venda estornada continua listada na data original. O número de registros inclui todos os estados do recorte. Valor total e médio consideram somente vendas confirmadas e vigentes. Abra **Como registrar uma venda** para ver o caminho do cadastro até o recibo e a preparação da nota fiscal. Cidade e endereço seguem o primeiro endereço ativo da ficha na filial. A lista mostra esses dados somente com a permissão **Clientes**.

As datas incluem os dias inicial e final no horário de Brasília. As duas APIs de consulta usam `q`, `situacao`, `criacao_de`, `criacao_ate`, `periodo_de`, `periodo_ate`, `cidade`, `ordenar` e `p`. Em `/extintores/api/v1/orcamentos/consulta`, o segundo período é a validade. Em `/extintores/api/v1/balcao/consulta`, é a confirmação da venda. As rotas anteriores de listagem mantêm seus contratos.

### Controle de estoque de Extintores

Abra **Controle de estoque** para consultar os lotes da filial. A busca aceita nome, código ou lote. Combine situação, marca, categoria, tipo de produto e faixa de saldo. Ordene por nome, código, marca ou saldo. O código abre a ficha com o histórico e as ações de movimentação, edição e conferência.

**Chegando** soma as quantidades ainda a receber das compras pendentes e parciais. **Saindo** soma as quantidades dos rascunhos de balcão ativos. Rascunhos indicam demanda prevista. O estoque baixa na confirmação da venda, e o estorno repõe a quantidade. A ficha lista as compras e permite abri-las. Usuários com Financeiro também podem consultar as vendas de origem.

Os indicadores financeiros consideram todos os lotes do recorte filtrado, em todas as páginas. **Valor de custo em estoque** soma a valoração registrada dos lotes com saldo positivo. **Valor de venda esperado** usa o saldo positivo e o preço padrão dos lotes vendáveis com preço cadastrado. **Margem potencial** calcula a diferença entre venda e custo somente nos lotes vendáveis com os dois valores. A tela indica quantos lotes aguardam informação.

A API `GET /extintores/api/v1/estoque/controle` usa `q`, `categoria`, `marca`, `tipo`, `quantidade`, `ordenar`, `arquivados`, `page` e `size`. O detalhe da previsão está em `GET /extintores/api/v1/estoque/{id}/previsao`, com paginação por `entradas` e `saidas`. A rota `GET /extintores/api/v1/estoque` mantém o retorno anterior.

### Vendedores e cadastros auxiliares de Extintores

Abra **Vendedores** para pesquisar por nome ou razão social, cidade e situação e ordenar por nome ou cidade. **Novo vendedor** abre a ficha de equipe com a classificação comercial aplicada. Use a ficha em **Funcionários** para incluir alguém que já está na equipe. Cidade, endereço, telefones e situação pertencem à filial em uso. A classificação de vendedor usa a mesma ficha e mantém o vínculo de usuário já existente.

Abra **Cadastros auxiliares** para cadastrar, editar, arquivar ou restaurar marcas, tipos de produto, métodos de venda e categorias de despesa. Marcas e tipos exigem administração com **Operações**. Métodos e categorias exigem administração com **Financeiro**. O tipo de produto é uma classificação complementar no estoque. As categorias operacionais **Peça**, **Consumível** e **Selo** continuam determinando as regras da oficina. As marcas e categorias cadastradas aparecem nas sugestões. O balcão oferece os métodos padrão e os nomes ativos cadastrados na filial.

Os materiais, vendas e despesas guardam os nomes usados no momento do registro. Arquivar retira uma opção das seleções para novos registros. Um rascunho de venda ou uma recorrência já configurada pode continuar usando sua classificação registrada. A API expõe a carteira em `GET /extintores/api/v1/vendedores`. O cadastro usa a API de funcionários com `seller: true`. A API de catálogos está em `/extintores/api/v1/auxiliares`. No estoque, `productType` é opcional. Omitir o campo na edição preserva a classificação e enviar uma string vazia a retira.

A migração 59 acrescenta `seller` à ficha de funcionário, `product_type` ao material e cria `extintores_auxiliar_oficina`. Execute `--migrate` com `TONNI_PRODUCT=extintores` e conceda `SELECT, INSERT, UPDATE` na nova tabela à conta web. Os funcionários existentes podem ser classificados como vendedores pela ficha. Inclua a nova tabela no backup do segmento.

### Lista de ordens em Extintores

Em **Ordens de serviço**, filtre pelas datas de criação, agendamento e conclusão. Os limites são inclusivos e podem ser usados juntos. A data de agendamento procura um compromisso vinculado sem cancelamento, inclusive nas ordens que já foram concluídas. Em **Mais filtros**, pesquise por código, serviço, detalhes ou nome do cliente. O administrador pode filtrar por técnico.

A lista separa **Abertas**, **Agendadas**, **Concluídas** e **Arquivadas**. Uma ordem em andamento entra em Agendadas enquanto tem compromisso vinculado que ainda aguarda a etapa correspondente. **Todas** reúne as ordens ativas. Cada aba mantém os filtros e informa a contagem. O total e a média da aba exigem **Financeiro**. O valor previsto aparece identificado enquanto o valor final ainda não foi registrado. Telefones e cidade exigem permissão de **Clientes**. A cidade prioriza o endereço selecionado na abertura. O técnico consulta as ordens atribuídas a ele.

**Nova ordem de serviço** e **Editar operação** usam o formulário de ordem. Ao voltar da ficha ou cancelar o formulário, o recorte da lista é preservado. A API `GET /extintores/api/v1/ordens/consulta` aceita `q`, `tecnico`, `situacao`, `ordenar`, `p` e os pares `criada-de` e `criada-ate`, `agendada-de` e `agendada-ate`, `concluida-de` e `concluida-ate` em ISO. A rota existente `GET /extintores/api/v1/ordens` mantém o retorno anterior.

### Abertura de ordens em Extintores

No quadro de ordens, use **Nova ordem**. Cadastro e edição usam o mesmo formulário. Selecione o cliente antes de escolher um endereço de atendimento e um contato de WhatsApp da filial. Informe os detalhes, a data do prazo e, se combinado com o cliente, a hora prometida. A ordem guarda o endereço de atendimento utilizado na rota e na impressão da agenda. Retire a ordem da rota antes de trocar o endereço. Ao complementar uma ordem antiga já roteada, o formulário conserva o endereço da parada.

A permissão Clientes libera a escolha de contatos e endereços. O administrador com Financeiro pode gravar o valor previsto. O orçamento usa esse valor como sugestão quando a ordem tem um único item ou nenhum e a recarga programada não trouxe preço próprio. O valor efetivo vem da aprovação do orçamento. O aviso de ordem pronta pré-seleciona o contato enquanto ele estiver ativo e habilitado para WhatsApp.

A migração 57 cria `extintores_abertura_oficina` e amplia o endereço da parada em `extintores_rota_coleta_parada`. A aplicação recebe leitura e gravação da abertura. O worker lê as colunas de escopo e endereço usadas no PDF da agenda. Inclua `extintores_abertura_oficina` no backup do segmento.

### Minha assinatura em Extintores

Na matriz, abra **Minha assinatura** com perfil Administrador e permissão Financeiro. A tela mostra plano, mensalidade, confirmação do pagamento, vigência e faturas. Confira a oferta antes de emitir uma fatura. A confirmação do pagamento ativa o período correspondente. Empresas que ainda não têm pagamento confirmado mantêm o acesso anterior.

Use **Cancelar assinatura** para conferir a data final antes de confirmar. Os períodos já pagos seguem disponíveis até o vencimento. A confirmação encerra as faturas pendentes sem pagamento em conferência. Se houver um Pix em conferência, o faturamento precisa resolver a pendência antes do cancelamento. Durante a vigência, **Retirar cancelamento** restaura o estado da assinatura. A retirada preserva o histórico das faturas canceladas.

Após a última vigência paga, o acesso operacional da empresa fica suspenso, inclusive para as filiais e pela API. A conta, a troca de contexto, o Suporte Técnico e a assinatura ficam acessíveis conforme as permissões. Os dados operacionais ficam armazenados. A confirmação de um novo período reabre a operação no mesmo cadastro.

A migração 56 cria `extintores_assinatura_tonni_oferta` e `extintores_assinatura_tonni_fatura` no `tonni_core`. Inclua as duas tabelas e o chaveiro de Extintores no backup. Use `dotnet Tonni.Worker.dll --plano-extintores` com `TONNI_EXTINGUISHER_PLAN_DATABASE` e `TONNI_EXTINGUISHER_PLAN_INPUT`. Para confirmar pagamentos, informe também `TONNI_EXTINGUISHER_PLAN_OPERATOR`. O JSON administrativo aceita `publicar-oferta`, `listar-ofertas`, `listar-faturas` e `confirmar-pagamento`, com o mesmo contrato da assinatura de Climatização.

Configure o Pix em `Tonni:ExtinguisherPlan:Pix`. A conciliação opcional usa `Tonni:ExtinguisherPlan:PixReconciliation`, com o chaveiro do próprio segmento e conta de faturamento separada. Homologue com credenciais do piloto antes de ativar. A API da empresa está em `/extintores/api/v1/administracao/assinatura`, incluindo a prévia, a emissão e as ações de cancelamento e retirada.

### Resumo de validades em Extintores

Abra **Painel de validades**, ajuste filial, pesquisa, data de referência, intervalo, próxima revisão e situação e selecione **Consultar**. O **Resumo do recorte** distribui o total da tabela entre vencidos, a vencer no intervalo, em dia após o intervalo e sem prazo. Os atalhos de 7 e 30 dias consideram a filial, a busca e as datas, para que você possa trocar de situação a partir do resultado atual.

Use **Baixar resumo (PDF)** para obter os totais agregados. **Compartilhar resumo** prepara o arquivo; **Escolher aplicativo** abre o seletor no dispositivo quando ele aceita PDF. **Salvar PDF para anexar** baixa a mesma cópia. O arquivo indica o período, a situação e se houve busca, sem reproduzir o termo buscado, as fichas dos clientes ou a lista dos equipamentos. Os formatos detalhados continuam disponíveis em **Exportar CSV** e **Baixar PDF detalhado**.

A API oferece `GET /extintores/api/v1/validade/resumo` e `GET /extintores/api/v1/validade/resumo.pdf`. As duas rotas aceitam `filial`, `q`, `data`, `dias`, `situacao`, `inicio` e `fim`. O serviço verifica o acesso a Relatórios na filial selecionada e registra consultas e exportações.

### Documentos e comunicação em Recargas programadas

Abra o plano e selecione **Baixar PDF do plano**. O PDF reúne cliente, número de série, periodicidade e próxima data prevista. Em **Documento e envios**, administradores com Financeiro podem baixar uma via com valor previsto. As mensagens para o cliente usam o PDF sem valor e sem observações internas.

Com Operações e Clientes, selecione o destinatário cadastrado para enfileirar o PDF por e-mail ou revisar o texto e abrir a conversa no WhatsApp. A fila confere a autorização e as revisões do plano, do equipamento, do cadastro e do destinatário. Mudanças nessas informações podem encerrar o envio como desatualizado. Use o histórico do documento para consultar o resultado. Se a recarga foi concluída e a sua ordem gerou cobrança elegível, abra **Preparar NFS-e** no histórico de compromissos para preencher a origem no emissor.

A migração 55 cria `extintores_plano_recarga_envio` no `tonni_core`. Inclua-a no backup de Extintores e aplique as concessões da conta web e do worker antes de iniciar a nova versão. A fila usa `oficina.plano_recarga_enviar` e o SMTP do segmento. A API fica em `/extintores/api/v1/recargas-programadas/{id}/documento`.

### Aviso de ordem pronta em Extintores

Na coluna **Pronto** do quadro, use **Avisar pelo WhatsApp**. Confira a mensagem, selecione um destinatário e abra a conversa para enviar. Cadastre o número em **Contatos** da filial e selecione WhatsApp como canal preferido. O Tonni verifica novamente a situação da ordem, a atribuição, a filial e a revisão do contato ao preparar o link. A auditoria registra a prévia e a geração do link. A entrega da mensagem é acompanhada na conversa do WhatsApp.

### Anexos de Água e Gás

Abra **Anexos** no menu para pesquisar pelo código do anexo ou do pedido, assunto, nome do arquivo ou descrição. Use o filtro de origem para listar anexos do pedido ou da parada da rota. **Anexos do pedido** abre a carteira filtrada. **Anexar arquivo à parada** abre a ficha com o pedido e a parada preenchidos. A rota deve estar despachada ou concluída.

Envie um PNG, JPEG, WebP, PDF, TXT ou CSV de até 3 MB. A ficha mostra a origem, o autor e a data, oferece prévia de imagens e permite baixar o arquivo original. O formulário de edição permite alterar a descrição, arquivar e restaurar. O filtro **Arquivados** continua disponível para consulta. O download volta a funcionar após a restauração.

O administrador com acesso operacional trabalha com os pedidos da filial atual. O técnico com essa permissão acessa os pedidos atribuídos e edita os anexos que enviou. O Tonni valida o conteúdo e a autorização em cada acesso. O armazenamento é privado e a auditoria registra consultas, downloads e alterações. A API fica em `/agua-e-gas/api/v1/anexos`.

A revisão 32 cria `agua_e_gas_anexo_pedido` no `tonni_core` e vincula a parada pela empresa, filial e pedido. Use `--mysql-prepare` na implantação e configure o armazenamento privado e o verificador de arquivos do segmento.

### Anexos de Extintores

Use **Anexos** para localizar arquivos por código, ordem, assunto, nome, descrição ou origem. A ordem e o compromisso oferecem atalhos para o cadastro. Vincule um arquivo de até 3 MB a uma ordem, com opção de indicar o compromisso. Os formatos aceitos são PNG, JPEG, WebP, PDF, TXT e CSV. O sistema valida o conteúdo e usa o verificador configurado antes de gravar no armazenamento privado.

Na ficha do anexo, consulte a origem e baixe o original. Imagens têm prévia. O formulário de edição permite atualizar a descrição e arquivar ou restaurar. Administradores editam os anexos da filial. Técnicos acessam ordens atribuídas e editam os arquivos que adicionaram. A migração 52 cria `extintores_anexo_oficina` no `tonni_core`. A API de consulta, envio e download fica em `/extintores/api/v1/anexos`.

### Funcionários e técnicos de Extintores

Abra **Funcionários** para consultar os registros da filial. A aba **Técnicos** mostra as fichas marcadas para a equipe técnica e oferece os filtros por busca, cidade e situação. Cadastro e edição usam a mesma ficha. O nome e a função são obrigatórios. O CPF fica protegido e a consulta mostra os quatro últimos dígitos. Administradores com Financeiro podem cadastrar e consultar o percentual de comissão.

Use **Usuário da filial** para vincular uma conta disponível ou escolha **Convidar para acessar** na ficha ativa com e-mail. O convite concede as permissões escolhidas na filial da ficha. Pode usar um grupo de permissões dessa filial. O aceite liga a conta à ficha e o vínculo aparece em **Equipe**. A coluna **Login** mostra o usuário de entrada e o filtro busca pelo login nas filiais que o administrador gerencia. Para alterar e-mail, situação ou vínculo de uma ficha com convite pendente, revogue o convite primeiro. A situação da ficha registra o cadastro de pessoal. **Equipe** controla a situação de acesso, e as ordens usam os vínculos operacionais da filial.

A migração 50 cria `extintores_funcionario_oficina` no `tonni_core`. Use `--mysql-prepare` na implantação. A API em `/extintores/api/v1/funcionarios` atende lista, ficha, consulta de usuários disponíveis, cadastro e edição. Use `tecnicos=true` para a carteira técnica. Para atualizar o percentual, informe `setCommission=true`. A auditoria registra os acessos e alterações à ficha.

### Grupos de permissões de Extintores

Em **Perfis e permissões**, selecione a filial e use **Novo grupo de permissões**. Informe o nome, escolha Administrador ou Técnico e marque as permissões. A mesma ficha permite alterar a descrição, as permissões e a situação. Um administrador com gestão de usuários pode criar e alterar grupos nas filiais que administra.

Ao criar um convite ou editar um vínculo em **Equipe**, selecione um grupo ativo da mesma filial. O grupo define o perfil e as permissões daquele vínculo. A revisão usada no convite fica registrada. Edições e inativações do grupo preservam os convites já enviados e as permissões já concedidas. A auditoria registra consulta, criação, edição e aplicação do grupo.

A migração 49 de Extintores cria `extintores_modelo_acesso` e `extintores_convite_modelo_acesso` no `tonni_core`. Em uma implantação, use `--mysql-prepare` para aplicar as tabelas e atualizar as permissões da conta web. A API fica em `/extintores/api/v1/perfis/modelos`.

### Notas fiscais emitidas em Extintores

Use **NF-e emitidas** e **NFS-e emitidas** para conferir as autorizações registradas na filial em Homologação e Produção Restrita. **Novo documento** abre a preparação com o tipo selecionado. A ficha abre a origem e mantém o link de volta ao recorte da carteira. O download entrega o XML original registrado no retorno e exige permissão na filial do documento.

`GET /extintores/api/v1/fiscal/emitidas/{tipo}` aceita `nfe` ou `nfse`, com `q`, `inicio`, `fim` e `p`. O período inclusivo usa a data local do registro da autorização no Tonni. A data de emissão aparece separadamente quando está disponível no XML. A NF-e mostra número, série e operação do XML processado. A NFS-e mostra número e valor líquido do XML retornado. A carteira usa as permissões de administrador, Operações e Financeiro.

### Inutilização de numeração da NF-e em Extintores

Em **NF-e emitidas**, use **Inutilizar numeração**. Informe ano, série, números inicial e final e justificativa. A conferência mostra o CNPJ da filial e a faixa. A confirmação reserva os números no Tonni e coloca o pedido na fila `oficina.nfe_inutilizacao`. A emissão pelo Tonni também verifica essa reserva.

A versão 48 cria `extintores_nfe_inutilizacao`. Migre Extintores no `tonni_core` e aplique as concessões do provisionador. Reaproveite a configuração `Tonni:Nfe` de Homologação de Minas Gerais. O diretório de esquemas precisa conter `inutNFe_v4.00.xsd`, `retInutNFe_v4.00.xsd` e as dependências do pacote. O worker precisa do certificado configurado com chave privada. O worker valida o responsável e a filial, assina o pedido e salva o XML antes de transmitir.

A carteira mostra o código interno, a situação, o protocolo e os arquivos disponíveis. **Reenviar o mesmo pedido** repete o XML salvo quando o resultado ficou indefinido. Um retorno 563 com protocolo válido é registrado como protocolo recuperado. Conserve o retorno original para conferência. O teste externo com certificado do piloto está pendente. [MOC 7.0, seção de inutilização](https://www.nfe.fazenda.gov.br/portal/exibirArquivo.aspx?AspxAutoDetectCookieSupport=1&conteudo=LrBx7WT9PuA%3D#page=78) · [Serviços da SEFAZ-MG](https://portalsped.fazenda.mg.gov.br/spedmg/nfe/webservices/)

A API usa `/extintores/api/v1/fiscal/inutilizacoes`. O `POST /previa` retorna a confirmação exigida pelo `POST` de criação. A ficha e os XMLs são consultados por identificador. O reenvio usa `POST /{id}/reenviar` e a versão vigente.

### NF-e de produtos em Extintores e Água e Gás

Use `--mysql-prepare` para aplicar as tabelas e concessões. A conta web recebe `SELECT, INSERT, UPDATE` em `{prefixo}_nfe_envio`. O worker recebe `SELECT, UPDATE` nessa tabela e leitura das origens fiscais do produto. Em Água e Gás, a leitura inclui `ordem`, `ordem_evento` e `balcao_venda`. Atualize a web e os workers de cada segmento antes de ativar `oficina.nfe` e `agua.nfe`.

O piloto usa NF-e modelo 55, leiaute 4.00, emissão normal de saída em homologação de Minas Gerais e emitente com CNPJ numérico. Cadastre o emitente em `/{segmento}/fiscal/emitente`. Configure `Tonni__Nfe__HabilitarHomologacaoMg=true` e `Tonni__Nfe__Esquemas` com o diretório absoluto de XSD. Use o pacote completo e aplique as atualizações de leiaute vigentes. O diretório precisa conter `nfe`, `enviNFe`, `consSitNFe`, `retEnviNFe`, `retConsSitNFe` e `procNFe`, todos com o sufixo `_v4.00.xsd`, e as dependências originais. [Serviços de homologação da SEFAZ](https://hom.nfe.fazenda.gov.br/Portal/webServices.aspx?AspxAutoDetectCookieSupport=1&tipoConteudo=OUC%2FYVNWZfo%3D) · [Pacotes de esquemas](https://www.nfe.fazenda.gov.br/portal/listaConteudo.aspx?tipoConteudo=BMPFMBoln3w%3D)

Na web e no worker, configure `Tonni__Nfe__Credenciais__<empresaId>__<filialId>__InscricaoEstadual` e `Tonni__Nfe__Credenciais__<empresaId>__<filialId>__CertificadoSha256`. A identificação é o SHA-256 hexadecimal do certificado público. No cofre do worker, acrescente `Certificado` com o caminho do A1 e `Senha` com a senha no mesmo grupo. O XML informado precisa vir assinado pelo certificado configurado para a filial. A tributação, o credenciamento estadual e a assinatura válida são conferidos no piloto com o emitente.

`POST /{segmento}/api/v1/fiscal/{id}/nfe` aceita formulário multipart com `version`, `operation` e `xml`. `GET /{id}/nfe` retorna as tentativas no mesmo grupo. `POST /{id}/nfe/consultar` aceita `submission` e `version`. `GET /{id}/nfe/{envio}/xml` retorna o XML autorizado com protocolo, mediante autorização fiscal da filial. A fila usa envio síncrono de uma nota e preserva a chave durante a confirmação. Com retorno indefinido ou duplicidade, a ficha oferece consulta pela chave. A rejeição conclusiva libera a correção e uma nova tentativa. [Nota Técnica 2025.001](https://www.nfe.fazenda.gov.br/portal/exibirArquivo.aspx?AspxAutoDetectCookieSupport=1&conteudo=3NLMgy80wTE%3D#page=8)

### Assinatura de visita realizada em Climatização

A assinatura usa `climatizacao_registro_visita_clima` e `climatizacao_evidencia_visita_clima`. A aba de manutenção carrega o mesmo componente de desenho usado no modo de campo. A conta web grava a evidência e registra a auditoria. Inclua as tabelas, os eventos da ordem e as emissões em PDF no backup do segmento.

Em desenvolvimento, o scanner segue a configuração do ambiente. Em produção, configure o verificador de arquivos para aprovar a evidência antes de gravá-la. O desenho passa pela conferência de formato, dimensões, traço visível e limite do envio. As permissões da filial e a atribuição da ordem são reaplicadas na consulta e no download. A emissão preserva a imagem no conteúdo do PDF.

`POST /climatizacao/api/v1/visitas` e `PUT /climatizacao/api/v1/visitas/{id}/registro` aceitam `signatureDrawing` como PNG codificado em Base64 com o prefixo `data:image/png;base64,`. Uma imagem já existente pode ser enviada em `files` com `signature` igual a `true`. Selecione uma modalidade na mesma solicitação. A rota autenticada de arquivos usa `?inline=true` para exibir a assinatura na ficha.

### Sensores de temperatura em Climatização

A versão 28 acrescenta `climatizacao_sensor_clima`, `climatizacao_regra_alarme_clima`, `climatizacao_leitura_sensor_clima` e `climatizacao_alarme_clima`. O provisionamento concede consulta, inserção e atualização à conta web em sensores, regras e alarmes. Em leituras, a conta web recebe consulta e inserção. O serviço registra a medição, avalia as regras e abre a ordem em uma transação no MySQL, com bloqueio por sensor.

Para fontes externas, cadastre um sensor `Sitrad` ou `Controlador`, informe a referência de hardware e configure no servidor web `Tonni__Monitoramento__Conexoes__<sensorId>__Empresa`, `__Filial`, `__Responsavel` e `__ChaveSha256`. Use os identificadores com hífens. O responsável precisa ser administrador ativo com Operações na filial. Gere uma chave aleatória por sensor com pelo menos 32 bytes de entropia. Guarde somente o SHA-256 hexadecimal no Tonni e a chave no cofre do coletor. Remova a configuração ou substitua o hash para revogar a credencial.

O coletor envia uma medição via HTTPS para `POST /climatizacao/api/v1/telemetria/{sensorId}` com `Authorization: Bearer <chave>`. O JSON aceita `operation` como UUID único, `temperature` na unidade do sensor, `measured` em ISO 8601 com fuso e `hardware` igual à referência cadastrada. Para repetir uma entrega, use o mesmo UUID, horário e valor. O retorno informa se a leitura já existia e se as regras foram avaliadas. Leituras atrasadas ficam no histórico. Valide chegada, falha, retomada e ausência de duplicação no piloto.

Em Climatização, **Monitoramento → Conexões Sitrad** configura o coletor da rede do cliente. A conexão guarda servidor HTTPS, usuário, senha criptografada e, quando necessário, impressão do certificado. Cada ponto vincula um sensor Sitrad ao instrumento e ao canal da API. A credencial emitida para o coletor é distinta da credencial de telemetria por sensor. Consulte [Coletor Sitrad de Climatização](#coletor-sitrad-de-climatização).

### Certificado do eSocial em SST

No provedor de segredos do worker de SST, configure as chaves `Certificate`, `Password` e `Transmitter` sob o prefixo `Tonni:Esocial:Credentials:{empresaId}:{filialId}:{empregadorId}:{ambiente}:{referencia}`. Use os identificadores com hífens e o ambiente `homologacao` ou `producao`. `empregadorId` identifica o vínculo do cliente com a filial. `Certificate` aponta para o PFX acessível apenas ao worker e `Transmitter` contém o CPF ou CNPJ completo do transmissor. A aplicação web recebe a referência cadastrada no perfil e o caminho do XSD oficial por configuração. [Documentação técnica do eSocial](https://www.gov.br/esocial/pt-br/documentacao-tecnica/documentacao-tecnica)

Após cadastrar ou alterar o perfil em `/sst/config-esocial`, execute **Conferir certificado**. O worker verifica o arquivo A1, a chave privada, o transmissor informado na configuração, a validade e o XSD de envio. O histórico guarda a versão conferida e o resultado. A fila de transmissão exige a conferência vigente da mesma versão e o mesmo certificado no momento do processamento. O envio oficial usa produção restrita. A validação do titular, da procuração e dos retornos oficiais depende da homologação com uma credencial autorizada. [Orientações do eSocial sobre assinatura e procuração](https://www.gov.br/esocial/pt-br/acesso-ao-sistema/orientacoes-assinatura-digital-e-procuracao-eletronica)

Extraia `evtCAT.xsd`, `evtMonit.xsd`, `evtExpRisco.xsd`, `tipos.xsd` e `xmldsig-core-schema.xsd` do mesmo pacote oficial de leiautes e aponte `Tonni__Esocial__EventSchemas` para essa pasta. Configure o mesmo pacote na web e no worker. A aplicação valida o XML assinado localmente. A recepção oficial verifica a cadeia de confiança e os dados do empregador. Para homologar a rotina use a produção restrita, um empregador autorizado e o certificado do perfil. Se a revisão mostrar **Envio em verificação**, confirme a recepção no eSocial antes de preparar qualquer reenvio. [Pacotes de leiautes e manual do desenvolvedor](https://www.gov.br/esocial/pt-br/documentacao-tecnica/documentacao-tecnica)

Em homologação, `POST /sst/api/v1/eventos-esocial/{id}/assinaturas` aceita `operation`, `version`, `confirmed` e `xml`. Informe um XML UTF-8 sem assinatura de até 500 kB. A fila `esocial.assinatura` recebe o arquivo protegido e revalida revisão, origem, permissões e certificado antes de assinar. O resultado conserva o registro da tentativa e elimina o XML de entrada da fila. O XML assinado fica protegido na revisão. `GET /sst/api/v1/eventos-esocial/{id}/revisoes/{numero}/xml` exige autorização clínica e é auditado. A assinatura usa XMLDSig com RSA-SHA256 e só libera a confirmação de envio após validar o evento e o lote. [Manual do desenvolvedor do eSocial, seção 6.7](https://www.gov.br/esocial/pt-br/documentacao-tecnica/manuais/996775-manualorientacaodesenvolvedoresocialv1-16.pdf#page=24)

A implantação da assinatura reaproveita as tabelas de evento e fila. Use `--mysql-prepare` para aplicar as concessões ou conceda ao worker de SST `UPDATE (version)` em `sst_esocial_evento` e `sst_unidade`, e `INSERT` em `sst_auditoria`. O controle de revisão e o bloqueio da filial coordenam assinaturas concorrentes com as alterações da web. Compartilhe as mesmas chaves de proteção entre a web e o worker de SST. Para validar a integração, use o certificado do empregador ou de um procurador autorizado em produção restrita.

### SMTP das automações de SST

A migração SST 64 → 65 cria `sst_automacao_smtp` e `sst_automacao_smtp_teste` no banco `tonni_core`. Use `--mysql-prepare` para aplicar as concessões. Em implantação administrada, conceda à web `SELECT, INSERT, UPDATE` no perfil e `SELECT, INSERT` nas tentativas. Conceda ao worker `SELECT` no perfil e `SELECT, UPDATE` nas tentativas, além das permissões já usadas para consultar filial, usuário e vínculo, consumir a fila e inserir auditoria.

Configure web e worker de SST com o mesmo diretório persistente de chaves. Inclua as chaves no backup protegido do segmento para restaurar as senhas SMTP. O processamento elimina o conteúdo cifrado da tentativa quando registra o resultado. Testes pendentes revalidam o vínculo administrativo e a versão do perfil.

Para os servidores públicos, as portas aceitas são 25, 465, 587 e 2525. Configure o modo de segurança indicado pelo provedor. Em `Tonni__SstSmtp__TrustedRelays__0` e nos índices seguintes, cadastre os pares `host:porta` exatos para autorizar servidores privados ou portas personalizadas. Use a mesma lista na web e no worker. O envio sem criptografia só é permitido para relays autorizados que dispensem usuário e senha. STARTTLS exige a extensão TLS e o modo implícito estabelece TLS na conexão. Ambos verificam o certificado do servidor. [Opções de segurança do MailKit](https://mimekit.net/docs/html/T_MailKit_Security_SecureSocketOptions.htm)

O worker usa o perfil ativo da filial para enviar avisos de exames, links de documentos e pedidos de assinatura de EPI. Filiais sem perfil ativo usam o transporte padrão do segmento. Após configurar o provedor, envie um teste a um destinatário autorizado e confira o histórico em `/sst/automacoes/smtp`. A situação **Aceito pelo servidor** confirma a entrega ao relay. A caixa de entrada depende do processamento do provedor.

### Contatos da filial em SST

A migração SST 65 → 66 acrescenta tipo, marcadores, favorito e data de entrada a `sst_cliente_contato`. Execute `--migrate` com `TONNI_PRODUCT=sst`. O registro de criação na auditoria fornece a data dos contatos anteriores quando disponível. A ficha mostra **Sem registro** quando a data não está disponível. A conta da aplicação continua usando as concessões de leitura e gravação da tabela existente.

### Estrutura ocupacional em árvore e mapa

A carteira de empregadores usa `GET /sst/api/v1/empregadores`. A consulta exige a permissão **Clientes** na filial e registra a leitura na auditoria. Use `q`, `nome`, `email`, `inscricao`, `situacao`, `ordem`, `page` e `size`. As situações são `ativos`, `arquivados` e `todos`. Ordene por `nome`, `email`, `inscricao` ou `situacao` e prefixe o campo com `-` para inverter. Os tamanhos aceitos são 5, 10, 25, 50 e 100. O resultado inclui o total e a posição dos registros. A gravação usa as rotas existentes de clientes.

A migração SST 66 → 67 cria `sst_ambiente_externo`, acrescenta o grupo opcional ao vínculo local do empregador e a referência opcional do ambiente externo ao GHE. A chave estrangeira de empresa, filial e estabelecimento protege o vínculo. Execute `--migrate` com `TONNI_PRODUCT=sst` e aplique as concessões com `--mysql-prepare` ou conceda `SELECT, INSERT, UPDATE` para a conta web de SST na nova tabela.

A migração SST 67 → 68 torna `sst_programa_risco.group_id` opcional, acrescenta `external_environment_id` e valida no banco o vínculo ao estabelecimento da mesma empresa e filial. Execute `--migrate` com `TONNI_PRODUCT=sst` antes de atualizar a web. Inclua o PGR, as revisões e as tabelas da estrutura ocupacional no backup. Os PGRs anteriores preservam seu GHE e os arquivos emitidos.

A migração SST 68 → 69 acrescenta `sst_estabelecimento.inspection_report_emails`. Execute `--migrate` com `TONNI_PRODUCT=sst` antes de atualizar a web e inclua a tabela no backup. O cadastro e a edição usam as rotas atuais de `/sst/api/v1/estrutura/empregadores`. Envie `inspectionReportEmails` como texto com endereços separados por vírgula, ponto e vírgula ou quebra de linha. Omitir o campo preserva os endereços da ficha. Envie uma string vazia para removê-los.

Para listar a carteira paginada, use `GET /sst/api/v1/estrutura/empregadores/carteira` com `q`, `pai`, `nome`, `inscricao`, `empregador`, `responsavel`, `arquivados`, `ordem`, `page` e `size`. As ordenações são `nome`, `inscricao`, `empregador`, `responsavel` e `ultima-inspecao`, com prefixo `-` para inverter. A ficha e a carteira só retornam `lastInspectionId` e `lastInspectionDay` quando existe uma inspeção concluída visível no contexto operacional da pessoa.

A carteira em `GET /sst/api/v1/estrutura/setores/carteira` aceita `q`, `pai`, `estabelecimento`, `cbo`, `funcao`, `situacao`, `ordem`, `page` e `size`. Use `ativos`, `arquivados` ou `todos`, e ordene por `nome`, `estabelecimento` ou `cbo`. O prefixo `-` inverte a ordenação. O total `activeWorkerCount` considera os trabalhadores ativos vinculados à função e ao estabelecimento. A rota de trabalhadores aceita `funcaoId` e `pai` para consultar o mesmo recorte. Ambas as consultas usam a permissão de Operações da filial e registram auditoria.

A carteira em `GET /sst/api/v1/estrutura/trabalhadores/carteira` aceita `q`, `pai`, `funcaoId`, `ghe`, `nome`, `matricula`, `estabelecimento`, `funcao`, `situacao`, `ordem`, `page` e `size`, além dos filtros anteriores de vínculo, exames, afastamentos e S-2240. Ordene por `nome`, `estabelecimento`, `matricula`, `funcao` ou `ghe`, com prefixo `-` para inverter. A resposta inclui os GHEs ativos por trabalhador. A rota anterior `GET /sst/api/v1/estrutura/trabalhadores` mantém a lista. Para consultar por CPF, envie `{"cpf":"..."}` a `POST /sst/api/v1/estrutura/trabalhadores/carteira/busca-cpf` e use o valor de `filtro` no parâmetro `buscaCpf`. A proteção usa o diretório de chaves já configurado para SST. O filtro tem validade de 20 minutos e depende do mesmo usuário, empresa e filial. O CPF e seu índice ficam fora da resposta da carteira e da auditoria.

A migração SST 69 → 70 cria `sst_trabalhador_transferencia` e `sst_trabalhador_transferencia_item`. Execute `--migrate` com `TONNI_PRODUCT=sst`, conceda `SELECT, INSERT` à conta web nas duas tabelas e inclua ambas no backup. O provisionador `--mysql-prepare` já inclui essas concessões. As chaves compostas vinculam os cadastros anterior e novo à empresa, à filial e aos estabelecimentos do lote. O índice de busca por CPF usa a mesma chave de SST da filial. A confirmação lê o estado atual sob o bloqueio da filial e reapresenta o recibo em um reenvio da mesma prévia válida.

A API usa `/sst/api/v1/estrutura/trabalhadores/transferencias`. Use `GET /candidatos` com `origem`, `q` e `page`. Envie `source`, `destination`, `reason` e `lines` a `POST /previa`. Cada item de `lines` recebe `worker`, `version`, `role`, `registration`, `employment` e `admission` quando muda o empregador. Envie o `token` da resposta como `previa` a `POST /confirmar` em até 20 minutos, com o mesmo usuário, empresa e filial. A lista paginada na raiz e o recibo em `GET /{id}` exigem Operações na filial. A seleção, a prévia e a confirmação exigem também perfil Administrador.

A migração SST 70 → 71 acrescenta `term_number` a `sst_epi_assinatura`. Cada assinatura referencia uma entrega, um kit ou um termo do trabalhador. Entregas e kits anteriores preservam seus identificadores, arquivos e protocolos. Execute `--migrate` para SST antes de atualizar a web e o worker. O backup preserva a tabela de assinaturas, os contatos protegidos e as chaves já usadas na confirmação por e-mail. O trabalho assíncrono de e-mail mantém o tipo `sst.epi_assinatura_codigo`.

O termo usa `/sst/api/v1/epis/assinaturas/termo/{trabalhador}` para histórico e emissão. `GET /documento` oferece a prévia ou a cópia do termo emitido. A emissão recebe `expiresOn` e devolve o convite. Operações e Relatórios dão acesso ao documento e ao protocolo, e o administrador pode gerar ou revogar o convite na filial. O protocolo usa a rota existente `/sst/api/v1/epis/assinaturas/{assinatura}/protocolo`. Mantenha os convites e os códigos fora dos logs.

A migração SST 71 → 72 acrescenta `supervisor` a `sst_trabalhador_vinculo`, com valor inicial falso para os vínculos existentes. Execute `--migrate` com `TONNI_PRODUCT=sst`. A web reaproveita as permissões da tabela. A carteira de trabalhadores aceita `encarregados=true`. Envie `supervisor` no cadastro ou na edição para marcar ou desmarcar. Omitir o campo em edições preserva a classificação. A transferência abre o novo vínculo com a classificação desmarcada até que a função no destino seja conferida.

Em `GET /sst/api/v1/profissionais`, `visao=instrutores` inclui a categoria Instrutor e os profissionais vinculados a turmas. O filtro `visao=saude` retorna Medicina e Enfermagem. As categorias cadastrais mantêm os controles próprios de autorização clínica. A consulta de candidaturas usa `GET /sst/api/v1/cipa/candidaturas` com `q`, `empregador`, `estabelecimento`, `situacao`, `arquivados` e `p`. Aceita `registradas`, `retiradas` ou `todas`. A visibilidade segue a regra de ciclos da CIPA na filial, incluindo a restrição por responsável para técnicos.

A migração SST 72 → 73 acrescenta `state_code` a `sst_estabelecimento` e cria `sst_instrutor_uf` e `sst_instrutor_modelo`. Execute `--migrate` com `TONNI_PRODUCT=sst`, inclua as tabelas no backup e conceda `SELECT, INSERT, DELETE` à conta web. O provisionador `--mysql-prepare` aplica essas concessões. A UF começa vazia nos cadastros existentes. Os instrutores anteriores ficam disponíveis conforme o empregador e a validade da credencial, com atuação aberta em UFs e modelos.

Envie `stateCode` ao cadastrar ou editar estabelecimentos em `/sst/api/v1/estrutura/empregadores`. Envie `instructorStates` e `instructorCourses` ao cadastrar ou editar profissionais. Use uma string vazia para limpar a UF e uma lista vazia para remover a restrição por UF ou por modelo. Omitir um campo preserva o dado existente. O detalhe do profissional retorna as listas em `instructor.states` e `instructor.courses`. Consulte os instrutores elegíveis em `GET /sst/api/v1/treinamentos/instrutores` com `estabelecimento`, `modelo` opcional e `dia` opcional. A gravação da turma revalida o vínculo sob o bloqueio da filial.

Em `/sst/api/v1/prevencao/pgr`, envie `site` e, opcionalmente, `externalEnvironment` ou `source` com o GHE. A criação por GHE continua aceitando apenas `source` para identificar o recorte. A lista aceita `estabelecimento` e `ambienteExterno`. A prévia inclui `scope` e `matrix`. Gere uma nova prévia se os dados do recorte mudarem antes da emissão.

Em `GET /sst/api/v1/inspecoes/relatorio`, informe `pai` com o estabelecimento, `setor` e as datas `de` e `ate`. Os demais filtros são `checklist`, `situacao`, `acoes` e `situacaoAcao`. O parâmetro `formato` aceita `pdf`, `docx`, `rtf` e `xlsx`. O relatório exige Operações e Relatórios na filial, aplica o mesmo escopo de inspeções e ações da interface e registra a exportação na auditoria. A consulta usa o esquema vigente. Se o recorte ultrapassar 200 inspeções ou 2.000 ações, reduza o período ou aplique outros filtros.

### Cadastro comercial de Energia Solar

A versão 14 acrescenta as tabelas `energia_solar_unidade_consumidora_solar`, `energia_solar_premissa_solar`, `energia_solar_conta_referencia_solar`, `energia_solar_oportunidade_solar`, `energia_solar_oportunidade_solar_evento` e `energia_solar_ordem_origem_solar`. O provisionador aplica a chave de escopo do catálogo anterior e concede os acessos da aplicação web. A referência de cada unidade anterior continua disponível e pode receber os campos novos por edição.

A web guarda a conta privada no banco, verifica tamanho, conteúdo e scanner, e revalida a autorização no download. Configure o scanner de arquivos da instância antes de habilitar o envio de arquivos em produção. A API do segmento fornece `/energia-solar/api/v1/unidades`, `/energia-solar/api/v1/consumo` e `/energia-solar/api/v1/oportunidades`. Os cadastros de unidade e cenário aceitam JSON ou formulário multipart com os dados JSON no campo `dados` e uma conta de até 3 MB. As alterações usam a revisão atual e o mesmo controle de acesso das telas.

### Engenharia de Energia Solar

A versão 15 acrescenta `energia_solar_item_projeto_solar`, `energia_solar_fonte_geracao_solar` e `energia_solar_dimensionamento_solar` no banco `tonni_core`. A migração cria as referências compostas por empresa e filial e o índice que garante um cenário selecionado por operação. Aplique `--mysql-prepare` para atualizar as tabelas e as permissões do usuário web. Os endpoints ficam em `/energia-solar/api/v1/catalogo`, `/energia-solar/api/v1/irradiancia` e `/energia-solar/api/v1/dimensionamento`.

Permita saída HTTPS para `re.jrc.ec.europa.eu` para consultar o PVGIS 5.3. A requisição envia coordenadas, orientação, perdas e potência de referência de 1 kWp. A prévia autorizada vale por 20 minutos, vinculada à revisão dos dados, ao usuário, à empresa e à filial. O salvamento conserva a resposta com a mesma prévia. A fonte técnica manual continua disponível na mesma tela. O dimensionamento preserva a revisão de consumo, módulo e fonte para consulta por operação. [Documentação da API do PVGIS](https://joint-research-centre.ec.europa.eu/photovoltaic-geographical-information-system-pvgis/using-pvgis-5/api-non-interactive-service_en)

A versão 16 cria `energia_solar_arranjo_solar` e a chave do dimensionamento por empresa, filial e operação. Aplique com `--mysql-prepare`. A API `/energia-solar/api/v1/projeto-tecnico` aceita JSON ou formulário multipart com dados no campo `dados` e uma planta de até 3 MB. A planta fica no banco com o arranjo, passa pela verificação de conteúdo e pelo scanner configurado, e tem download autenticado. Aprovações, exportações e downloads da planta geram registros de auditoria. Propostas criadas a partir do dimensionamento registrado exigem um arranjo aprovado. O arranjo fica reservado enquanto a proposta aguarda aprovação e permanece vinculado após o registro.

A versão 17 cria `energia_solar_comparativo_solar`, com escopo de operação e vínculo composto ao cenário escolhido. Aplique com `--mysql-prepare`. Os endpoints ficam em `/energia-solar/api/v1/cenarios`. Cadastros, prévias, vínculos e PDFs exigem Operações e Financeiro na filial. O índice permite um comparativo vinculado por operação. A troca do dimensionamento desfaz o vínculo antes do registro. Ao preparar a proposta, o comparativo permanece fixo durante a aprovação e depois de registrada a etapa. O cenário, a tarifa, os custos e os resultados calculados ficam guardados na revisão do comparativo.

### Propostas de Energia Solar

A versão 18 cria `energia_solar_proposta_solar` e `energia_solar_proposta_solar_revisao`. Aplique com `--mysql-prepare`. O vínculo composto por empresa, filial e operação garante escopo para proposta, registro e aceite. Uma proposta pode ter um rascunho ativo. A API `/energia-solar/api/v1/propostas` exige Operações e Financeiro e usa as mesmas regras das telas.

A revisão publicada conserva itens, custos, margem, pagamento, validade e origem técnica. O PDF vincula a publicação ao evento de registro e à revisão do modelo de documento. A prévia de envio mostra os dados comerciais para conferência. A reapresentação fica disponível antes do aceite, quando as etapas de proposta e aceite são consecutivas, e reabre a etapa de proposta com uma nova versão da operação. O aceite registra a revisão publicada vigente e sua data deve estar dentro da validade.

A versão 25 acrescenta `solar_proposal_defaults_json` a `energia_solar_unidade`. Aplique `--migrate` com `TONNI_PRODUCT=energia-solar` antes de atualizar a web. As concessões atuais da tabela atendem à alteração. Inclua a coluna nos backups do segmento. A API GET e PUT em `/energia-solar/api/v1/configuracao/propostas` exige Administrador, Operações e Financeiro na filial. O PUT recebe `version`, `validityDays`, `markExpired`, `template`, `commercialNotes`, `terms` e `design` com `tariff`, `sunHours`, `loss` e `moduleWatts`.

No cadastro da proposta pela API, omitir a validade usa o prazo configurado quando não há validade vigente da revisão de origem. Omitir os textos preserva os termos da origem ou usa os padrões na primeira proposta. Envie texto vazio para limpar o campo e o UUID vazio em `template` para escolher **Sem modelo**. A reapresentação conserva a política de expiração da proposta de origem. A auditoria do ajuste identifica a filial e o autor da operação.

A versão 26 acrescenta `share_hash`, `share_secret`, `share_until` e `share_revoked_at` e um índice único em `energia_solar_proposta_solar_revisao`. Execute `--migrate` com `TONNI_PRODUCT=energia-solar` antes de iniciar a nova versão web. As concessões atuais da tabela atendem à alteração. Preserve a tabela e o chaveiro do produto no backup. O campo `linkDays` configura o prazo no PUT de padrões. Omitir o campo preserva o valor anterior, com padrão de sete dias.

Em `/energia-solar/api/v1/propostas/{id}/compartilhamento`, o GET informa a situação e a versão e o POST recebe `version` e `action` com `gerar` ou `revogar`. Consulte o endereço vigente em `/endereco` com a mesma permissão. O endereço tem origem em `Tonni:PublicOrigin`, com HTTPS em produção. A rota pública `/energia-solar/consultar-proposta` usa o código no fragmento e envia-o por formulário protegido. A resposta usa `no-store` e o arquivo é verificado contra a filial, a revisão, o vencimento e a revogação em cada consulta. A auditoria registra emissão do link, consulta administrativa, revogação, acesso público e download.

### Aceite e projetos de Energia Solar

A versão 19 cria `energia_solar_aceite_solar` e `energia_solar_projeto_fotovoltaico`. Aplique com `--mysql-prepare`. As chaves compostas ligam a revisão, a confirmação do aceite e o registro técnico à mesma empresa, filial e ordem. Cada operação pode originar um projeto. O escopo registra a revisão aceita e conserva o dimensionamento, o arranjo e os itens técnicos.

As APIs `/energia-solar/api/v1/aceite` e `/energia-solar/api/v1/projetos` aplicam as permissões e validações das telas. O comprovante fica no banco e exige autorização no download. O envio valida o conteúdo e usa o verificador de arquivos configurado na instância. O registro do projeto técnico aplica a aprovação da etapa e conserva o plano usado.

### Agenda de instalação de Energia Solar

A versão 20 cria `energia_solar_instalacao_solar_tarefa` e `energia_solar_instalacao_solar_foto`. Aplique com `--mysql-prepare`. As chaves compostas ligam tarefa ao projeto, evidência à tarefa e conclusão ao evento da ordem. A API `/energia-solar/api/v1/instalacao` aceita JSON ou formulário multipart com dados da tarefa em `dados`. Fotos exigem a mesma autorização da ficha e passam pelo verificador de arquivos.

O agendamento altera a versão da ordem e impede sobreposição na agenda do responsável dentro da filial. A fila de campo envia as confirmações junto do checklist, registra o resultado no evento da etapa e rejeita a versão desatualizada da ordem. As tarefas e fotos continuam no histórico da operação após a conclusão.

### Documentação técnica de Energia Solar

A versão 21 cria `energia_solar_documento_tecnico_solar` e `energia_solar_revisao_documento_solar`. Aplique com `--mysql-prepare`. As chaves compostas restringem o vínculo entre projeto, ordem, documento e revisão à mesma empresa e filial. O banco admite um rascunho ativo por documento. A aplicação preserva o arquivo de cada revisão publicada e registra alterações, publicações e acesso a arquivos na auditoria.

A API `/energia-solar/api/v1/documentos-tecnicos` aceita JSON ou formulário multipart com os dados em `dados` e um arquivo de até 3 MB. O verificador configurado no servidor avalia o arquivo antes de armazená-lo no MySQL. O arquivo é servido por uma rota autenticada sem cache. A homologação guarda o conjunto de revisões da tentativa aprovada. O PDF de entrega usa as referências do evento de entrega.

### Homologação de conexão de Energia Solar

A versão 22 cria `energia_solar_homologacao_solar` e `energia_solar_homologacao_solar_historico`. Aplique com `--mysql-prepare`. As chaves compostas ligam a ficha ao projeto e à ordem da mesma empresa e filial. O histórico mantém cada protocolo, retorno, reapresentação e aprovação. O identificador da operação permite repetir o envio sem duplicar eventos.

A API `/energia-solar/api/v1/homologacao` aceita JSON ou multipart no campo `dados`, com comprovante privado em PDF, PNG, JPEG ou WebP. O protocolo inicial e as reapresentações guardam as revisões técnicas publicadas usadas na tentativa. A aprovação da distribuidora é informada manualmente. O registro na ordem respeita as regras de aprovação da empresa. A automação com um portal externo depende da distribuidora e das credenciais do piloto.

### Entrega técnica de Energia Solar

A versão 24 cria `energia_solar_entrega_tecnica_solar`. Aplique com `--mysql-prepare` e conceda `SELECT, INSERT, UPDATE` na tabela à conta web de Energia Solar. A ficha e o evento final usam as chaves de empresa, filial e projeto. O comprovante usa o verificador de arquivos existente no produto e é disponibilizado por download autenticado. Os termos emitidos anteriormente continuam disponíveis pelo histórico da operação.

A API `/energia-solar/api/v1/entrega-tecnica` lista as entregas e aceita JSON ou multipart, com os dados em `dados` e comprovante opcional. `operation` identifica a solicitação e `version` protege a edição e a confirmação de gravações concorrentes. O detalhe oferece prévia e download do comprovante. A confirmação reutiliza a aprovação da ordem, e a emissão do termo recupera as revisões fixadas na ficha.

A versão 27 de Energia Solar acrescenta `solar_handover_term_json` em `energia_solar_unidade` e `term_settings_json` em `energia_solar_entrega_tecnica_solar`. Execute `--migrate` antes de publicar a web. As concessões existentes cobrem as colunas. As fichas anteriores conservam a composição da etapa e os PDFs registrados preservam o conteúdo emitido.

Em `/energia-solar/api/v1/configuracao/documentos`, o GET consulta e o PUT salva `template`, `signers`, `witnesses`, `pageInitials`, `parties`, `clauses` e `version`. O GET em `/modelos` lista as revisões publicadas permitidas. A ficha guarda a configuração capturada na criação e a etapa conserva essa versão no registro. A emissão reaproveita o histórico de documentos da ordem.

A versão 28 acrescenta os campos `term_share_*` e o índice único sobre `term_share_hash` em `energia_solar_entrega_tecnica_solar`. Aplique `--migrate`. A web usa as concessões da entrega técnica e o chaveiro do segmento para proteger o código. Inclua o chaveiro e as tabelas de entrega e documentos emitidos na cópia de segurança.

O PUT de `/energia-solar/api/v1/configuracao/documentos` aceita `linkDays` entre 1 e 365. A omissão conserva o prazo salvo. A validade de links existentes fica registrada na entrega. O GET autenticado em `/energia-solar/api/v1/entrega-tecnica/{id}/compartilhamento` retorna a situação, a data de vencimento e a versão. O POST recebe `version` e `action` com `gerar` ou `revogar`. O GET em `/endereco` obtém o link vigente com a mesma autorização.

A página pública `/energia-solar/consultar-termo` usa `Tonni:PublicOrigin`, com HTTPS em produção. O código segue no fragmento de URL e a consulta e o download usam POST. A resposta usa `no-store` e limite por endereço IP. O servidor confere o vínculo do PDF emitido com a entrega, a ordem e a filial a cada acesso. A auditoria registra geração, consulta administrativa, revogação, consulta pública e download pelo identificador da entrega.

A versão 29 acrescenta `term_code` e o índice único por empresa, filial e código na tabela `energia_solar_entrega_tecnica_solar`. Aplique `--migrate` para Energia Solar. A primeira emissão grava o código e o PDF na mesma transação. Repetir a emissão devolve o documento registrado. A prévia preserva o próximo número disponível. Os termos anteriores continuam acessíveis com os mesmos PDFs e endereços.

O PUT da configuração aceita `numbering.prefix` com duas letras e `numbering.nextNumber` de 1 a 999. Um objeto `numbering: {}` restaura a numeração automática. Omitir `numbering` conserva o padrão. O GET retorna `availableNumber` para séries personalizadas. O valor 1000 indica série esgotada. A emissão considera também os códigos dos termos antigos, inclusive de registros arquivados, antes de escolher o próximo número.

A versão 30 de Energia Solar cria `energia_solar_termo_solar_assinatura` e a chave única composta por empresa, filial, ordem e documento em `energia_solar_ordem_documento`. Execute `--migrate` para o segmento antes de publicar a web e o worker. Conceda à conta web `SELECT, INSERT, UPDATE` na tabela nova. A conta do worker precisa de `SELECT` na assinatura, acesso às colunas usadas para validar a entrega, ordem, cliente da filial e PDF emitido, e `INSERT` em auditoria. O provisionamento implementa as concessões em `LocalBootstrap`.

A assinatura fica desativada por padrão. O administrador com Operações habilita a filial com `electronicSignature` na configuração do termo. O GET e o POST em `/energia-solar/api/v1/entrega-tecnica/{id}/assinatura` consultam histórico e criam convite com `signer`, `email` e `expiresOn`. Em `/{invite}`, o GET de `/endereco` entrega o link vigente, o POST de `/revogar` recebe `version` e o GET de `/comprovante` baixa a evidência registrada. Alterações e downloads são auditados. Desativar a assinatura suspende o acesso público da filial e preserva os comprovantes administrativos. Se for reativada, convites ainda válidos voltam a funcionar.

A página pública `/energia-solar/assinar-termo` usa o código do convite no fragmento de URL. As respostas usam `no-store` e os formulários usam POST com proteção antifalsificação. O código de e-mail dura 15 minutos e admite até cinco tentativas. A prova de verificação dura 30 minutos. Há intervalo mínimo de um minuto e limite de dez pedidos por convite. O aceite registra nome, e-mail verificado, data e hora, texto de consentimento e o resumo SHA-256 do PDF original no comprovante individual. O PDF original é recuperado do histórico da ordem.

A fila `solar.termo_codigo` usa o e-mail transacional do worker. Configure a mesma instância do chaveiro de Energia Solar na web e no worker e mantenha sua cópia de segurança junto dos dados do segmento. Use um coletor local de e-mail em desenvolvimento. Na homologação, valide a configuração SMTP, o recebimento e o funcionamento do endereço público HTTPS antes de liberar as assinaturas.

### Conexão Meta em Energia Solar

A versão 31 cria `energia_solar_conexao_meta_solar`, com uma conexão por empresa e filial. Execute `--migrate` para Energia Solar e conceda `SELECT, INSERT, UPDATE` à conta web da instância nessa tabela. A credencial é protegida pelo chaveiro do segmento. Preserve as chaves e os dados do segmento na mesma cópia de segurança.

O administrador com Operações usa `/energia-solar/configuracao/meta`. Na API, o GET de `/energia-solar/api/v1/configuracao/meta` consulta a situação, os ativos vinculados e a versão. O POST de `/verificar` recebe `credential`, `version`, `manualAccounts` e `manualPage`. Uma credencial já armazenada pode ser reverificada omitindo `credential`. O retorno inclui os ativos verificados e um comprovante temporário, válido por dez minutos para o usuário, a filial e a versão. O PUT recebe `ticket`, `version`, `accounts`, `page`, `manualAccounts` e `manualPage`. O POST de `/desconectar` recebe `version` e remove a credencial ativa. A API mantém a versão para impedir gravações desatualizadas.

A versão padrão da Graph API é `v27.0` e pode ser definida em `Tonni:SolarMeta:GraphVersion`. Configure `Tonni:SolarMeta:AppSecret` nos segredos da instância se o aplicativo da Meta exigir a prova do segredo. Use as permissões de leitura aplicáveis às contas de anúncios e à página. A instância consulta o catálogo, confirma os identificadores solicitados e envia a credencial no cabeçalho de autorização. Em Desenvolvimento, `Tonni:SolarMeta:LocalSimulator` aceita uma origem HTTP de loopback para homologar o fluxo com dados fictícios. [Documentação de credenciais da Meta](https://developers.facebook.com/docs/graph-api/guides/explorer/) · [Documentação de contas de anúncio](https://developers.facebook.com/docs/graph-api/reference/ad-account/) · [Documentação de páginas vinculadas](https://www.postman.com/meta/facebook/request/bqfxwbp/get-access-tokens-of-pages-you-manage)

O GET de `/energia-solar/api/v1/marketing/anuncios` recebe `inicio` e `fim` em ISO e consulta até 93 dias de impressões e cliques por conta. Requer Operações e Relatórios na filial. O valor gasto e a moeda dependem também de Financeiro. A consulta usa a data de referência da Meta e apresenta as moedas por conta. A habilitação para dados reais depende de credenciais e ativos autorizados na Meta. [Documentação do relatório da Meta](https://developers.facebook.com/docs/graph-api/reference/adaccount/insights/)

As publicações da página vinculada aparecem em `/energia-solar/marketing/publicacoes`. A API usa `GET /energia-solar/api/v1/marketing/publicacoes` com cursor opcional em `depois`. O acesso exige Operações. O servidor obtém a credencial da página na Meta, lista as publicações emitidas e só oferece endereços HTTPS do Facebook. [Referência da Meta para publicações](https://developers.facebook.com/docs/graph-api/reference/page/published_posts/)

A versão 32 cria `energia_solar_contato_meta_solar`. Execute `--migrate` no segmento e conceda à conta web `SELECT, INSERT, UPDATE` na tabela. O banco vincula empresa, filial, origem e a oportunidade encaminhada. A importação deduplica pelo identificador da Meta, página, empresa e filial. E-mail e telefone são protegidos pelo chaveiro de Energia Solar. Preserve o chaveiro junto com a cópia de segurança.

A carteira em `/energia-solar/marketing/contatos-meta` e as operações da API sob `/energia-solar/api/v1/marketing/contatos-meta` exigem administrador com Operações e Clientes. Consulte `/formularios` e `/previa?formulario=...`. Envie os comprovantes dos itens escolhidos em `POST /importar` com `selection`. Os comprovantes expiram em dez minutos e são vinculados ao usuário, à filial, à página e à versão da conexão. A prévia interpreta nome, e-mail e telefone. O operador decide quais contatos importar. O envio pode ser repetido, e o identificador é recuperado sem duplicar a ficha. [Referência da Meta para formulários](https://developers.facebook.com/docs/graph-api/reference/page/leadgen_forms/) · [Referência da Meta para leitura de contatos de anúncios](https://developers.facebook.com/docs/marketing-api/guides/lead-ads/retrieving/v2.8/)

Use `GET /{id}` para a ficha. `POST /{id}/situacao` recebe `version` e `active` para arquivar ou restaurar. `POST /{id}/encaminhar` recebe `leadVersion` e `opportunity` com o mesmo contrato de cadastro do CRM. O Tonni vincula uma única oportunidade e preserva a origem Campanha. Consultas, importações, mudanças de situação e encaminhamentos são auditados. A homologação com dados reais depende das permissões de leitura da página, de recuperação de contatos e do aplicativo autorizado da Meta.

### Rastreamento de propostas em Energia Solar

A versão 33 acrescenta `solar_proposal_tracking_json` à filial e cria `energia_solar_medicao_proposta_solar`. Aplique `--migrate` em Energia Solar. Conceda à conta web `SELECT, INSERT, UPDATE` na tabela nova. Preserve a base e o chaveiro de Energia Solar na mesma política de cópia de segurança.

O administrador com Operações usa `GET /energia-solar/api/v1/configuracao/rastreamento` para consultar `settings`, `views` e `pdfRequests`. O PUT recebe `googleAnalytics`, `tagManager`, `tagManagerWithoutScripts`, `metaPixel`, `enabled` e `version`. Os campos recebem identificadores de fornecedores. A revisão da configuração controla alterações concorrentes e invalida autorizações anteriores.

Em `/energia-solar/consultar-proposta`, a escolha do visitante gera uma autorização de até 20 minutos, ligada à revisão e ao link vigente. A medição usa um quadro isolado com política de conteúdo própria. O evento carrega o tipo e a rota pública genérica. O Tonni registra uma visualização e uma solicitação de PDF por autorização e revalida a configuração e o link em cada evento. A solicitação de PDF é a ação do leitor, e a tela de configuração mostra os registros do Tonni. A verificação do domínio ocorre na configuração do domínio utilizado na homologação.

No Google Tag Manager, os nomes de evento são `tonni_proposta_visualizada` e `tonni_proposta_pdf_solicitado`. O GA4 direto recebe `page_view` e `proposta_pdf_solicitado`. O Pixel da Meta recebe `PageView` e `PropostaPdfSolicitado`. A opção sem JavaScript permite medir a visualização por meio do contêiner do Google Tag Manager. O ambiente Desenvolvimento simula os eventos sem acessar os provedores. Homologue as tags e os gatilhos no domínio do piloto. [Instalação da tag do Google](https://developers.google.com/tag-platform/gtagjs) · [Configuração do Google Tag Manager](https://developers.google.com/tag-platform/tag-manager/gateway/setup-guide) · [Eventos do Pixel da Meta](https://developers.facebook.com/docs/facebook-business-extension/fbe/guides/pixel-events/)

### Exportação de dados da empresa em Energia Solar

A versão 34 do MySQL cria `energia_solar_empresa_exportacao_solar` e `energia_solar_empresa_exportacao_solar_parte`. Execute `--migrate` para Energia Solar. A conta web insere solicitações e lê as próprias partes pelo serviço de exportação. A conta do worker lê os registros de negócio necessários, grava o ZIP e exclui as partes vencidas. As concessões exatas ficam no bloco de Energia Solar em `LocalBootstrap.cs`.

A web e o worker usam o mesmo chaveiro de Energia Solar. O worker consome `solar.empresa_exportar`, valida o solicitante e compõe uma cópia da matriz e das filiais. Cada parte de até 1 MB é protegida no MySQL. O pacote fica limitado a 64 MB compactados, 192 MB no processamento e 25 mil registros por planilha. O download exige sessão, revalida o escopo, confere a integridade e grava a auditoria. Após sete dias o arquivo fica indisponível. A manutenção periódica remove as partes expiradas e a lista conserva o protocolo e a situação.

Use GET e POST em `/energia-solar/api/v1/administracao/dados-da-empresa` para consultar o histórico e solicitar uma cópia. O POST recebe `operacao` e o cabeçalho antifalsificação. Use GET em `/{id}/arquivo` sob a mesma rota para download. Acompanhe a fila, os registros vencidos e o espaço ocupado durante a operação. Inclua o chaveiro nos procedimentos de recuperação do segmento.

### Suspensão e reativação da empresa em Energia Solar

A versão 35 do MySQL acrescenta `solar_closed_at` a `energia_solar_empresa`. Execute `--migrate` para Energia Solar. As empresas existentes começam com o campo vazio. A autorização, as rotas públicas, os chamados e o worker consultam o estado atual. O encerramento e a reativação bloqueiam a empresa durante a transição, conferem a revisão e registram a ação na auditoria.

A confirmação usa `POST /energia-solar/api/v1/administracao/dados-da-empresa/encerrar` com `versao` e `confirmacao`. A consulta da confirmação usa GET no mesmo endereço. Em `/energia-solar/api/v1/contexto/reativar-empresa`, GET lista empresas suspensas de que a conta é administradora. POST recebe `empresa` e `versao`. Os POSTs usam o cabeçalho antifalsificação. O worker não adquire novas tarefas da empresa suspensa e volta a considerar as tarefas após a reativação. O prazo de reativação é de 30 dias a partir do registro em UTC. A suspensão cancela faturas abertas e encerra os períodos pagos vigentes ou futuros e os acessos por cupom na mesma operação. A reativação usa o plano Gratuito e conserva o histórico.

#### Exclusão após a janela de reativação

A versão 36 do MySQL criou `energia_solar_empresa_exclusao_solar` e vinculou os novos convites de identidade à empresa. A versão 37 passou a excluir as faturas da assinatura. A versão 38 inclui os cupons resgatados pela empresa. Aplique `--migrate` para Energia Solar e conceda `EXECUTE` em `energia_solar_empresa_excluir_solar_v38` somente à conta do worker do produto. A conexão de migração define as permissões da rotina. Atualize a versão da rotina nas próximas migrações que acrescentarem tabelas da empresa.

O worker de Energia Solar confere as empresas vencidas a cada 15 minutos. O MySQL bloqueia a empresa e revalida o prazo de 30 dias pelo horário UTC antes da exclusão. O worker remove os objetos no prefixo da empresa do bucket privado `tonni-energia-solar`, incluindo anexos órfãos nesse prefixo. Em buckets com versionamento ativo ou suspenso, a remoção identifica versões e marcadores. Só então a rotina exclui os registros vinculados e grava o identificador e o horário de conclusão em uma transação. Os logins pessoais e os vínculos em outras empresas são preservados. [Listagem de versões do Amazon S3](https://docs.aws.amazon.com/AmazonS3/latest/API/API_ListObjectVersions.html) · [Exclusão de objetos e versões](https://docs.aws.amazon.com/AmazonS3/latest/userguide/DeletingObjects.html)

Configure `Tonni__S3Endpoint`, `Tonni__S3AccessKey` e `Tonni__S3SecretKey` no worker com acesso limitado ao bucket de Energia Solar. A credencial precisa consultar as regras de versionamento, listar e remover objetos. Em bucket versionado, conceda também listagem e exclusão de versões. Se o armazenamento falhar, a empresa continua suspensa para uma nova tentativa. Chaves de anexo fora do prefixo previsto bloqueiam a exclusão. Acompanhe os avisos do worker e os registros de conclusão. Antes de colocar um backup restaurado em serviço, concilie as exclusões registradas desde a data do backup.

### Assinatura de Energia Solar

A versão 37 do MySQL cria `energia_solar_plano_solar_oferta` e `energia_solar_plano_solar_fatura`. Aplique a migração de Energia Solar ao `tonni_core`, atualize as concessões do produto e mantenha o chaveiro do segmento na cópia de segurança. A conta web lê ofertas, emite faturas e grava cancelamentos. A conta do worker lê o histórico financeiro necessário para a exportação da empresa. Confirmações de pagamento usam uma conexão separada de faturamento. As permissões de cada papel estão no bloco de Energia Solar em `LocalBootstrap.cs`.

Cadastre as ofertas aprovadas e confirme os recebimentos por `dotnet Tonni.Worker.dll --plano-solar`. Use `TONNI_SOLAR_PLAN_DATABASE` para a conexão de faturamento e `TONNI_SOLAR_PLAN_INPUT` para o caminho de um JSON de instrução. A ação `listar-ofertas` lista as revisões. `publicar-oferta` recebe `offer` com `code`, `name`, `description`, `features`, `amount`, `published` e `version`. Use versão 0 para uma oferta nova e a revisão atual nas alterações. `listar-faturas` recebe `company`. `confirmar-pagamento` recebe `company`, `invoiceId` e `payment` com `reference`, `amount`, `paidOn` e `version`. Informe o operador responsável em `TONNI_SOLAR_PLAN_OPERATOR`. Confirme apenas o valor integral após conferir o recebimento no extrato. A referência é única e o reenvio dos mesmos dados devolve a confirmação anterior.

Para mostrar o Pix, configure `Tonni__SolarPlan__Pix__KeyType`, `Tonni__SolarPlan__Pix__Key`, `Tonni__SolarPlan__Pix__Receiver` e `Tonni__SolarPlan__Pix__City` no ambiente da web de Energia Solar. A fatura preserva os dados usados na emissão e protege a chave no chaveiro do produto. Cadastre dados comerciais aprovados antes da publicação.

A API da matriz com Financeiro fica em `/energia-solar/api/v1/administracao/assinatura`. GET aceita `p`. POST em `/previa` ou `/faturas` recebe `operationId`, `code` e `version`. GET em `/faturas/{id}` devolve o detalhe. POST em `/faturas/{id}/cancelar` ou `/faturas/{id}/cancelar-assinatura` recebe `version`. Os POSTs exigem o cabeçalho antifalsificação. As faturas são consultadas no escopo da empresa. O cancelamento preserva o comprovante e a exportação da empresa inclui o histórico de faturas. O processamento automático via Pix tem configuração própria, descrita abaixo.

#### Conciliação Pix de Energia Solar

A versão 40 acrescenta `pix_transaction_id`, `pix_checked_at`, `pix_review` e `pix_received_at` à tabela `energia_solar_plano_solar_fatura`. A migração conserva os identificadores Pix anteriores quando são únicos. Faturas legadas com identificadores repetidos ficam para confirmação manual. Novas faturas com Pix recebem um identificador aleatório e único. A web emite a referência e consulta a fatura. O worker de exportação lê a referência, o horário de recebimento e a situação de conferência.

A conciliação usa a consulta de recebimentos da Efí com escopo `pix.read`. Configure apenas no worker de Energia Solar as variáveis sob o prefixo `Tonni__SolarPlan__PixReconciliation__`. Use `Enabled=true`, `Environment=Homologacao` ou `Producao`, `ClientId`, `ClientSecret`, `Certificate` com o caminho do P12 e `CertificatePassword` quando houver. Em desenvolvimento, o worker aceita o ambiente bancário de homologação. A web conserva a configuração da chave Pix recebedora da assinatura. A inexistência de `Enabled` ou `Enabled=false` mantém a confirmação pelo faturamento. [Credenciais e certificado da Efí](https://dev.efipay.com.br/docs/api-pix/credenciais/) · [Consulta de Pix recebidos](https://dev.efipay.com.br/docs/api-pix/gestao-de-pix/) · [Identificador em QR estático no Banco Central](https://www.bcb.gov.br/content/estabilidadefinanceira/pix/Regulamento_Pix/II_ManualdePadroesparaIniciacaodoPix.pdf#page=14)

Em `Database`, use uma conta dedicada no banco do worker. A conta de conciliação lê `energia_solar_plano_solar_fatura` e atualiza apenas `payment_reference`, `confirmed_at`, `paid_on`, `confirmed_by`, `starts_on`, `ends_before`, `version`, `replaced_at`, `pix_checked_at`, `pix_review` e `pix_received_at`. Ela consulta a matriz por `id`, `company_id` e `headquarters` em `energia_solar_unidade`, insere auditoria e consulta e bloqueia a linha da empresa para confirmar o pagamento. Confira a permissão de leitura com bloqueio no MySQL do ambiente. A homologação deve verificar essas concessões e o retorno do banco com a chave do recebedor. [Leitura com bloqueio no MySQL](https://dev.mysql.com/doc/refman/8.0/en/innodb-locking-reads.html)

O worker consulta até 20 faturas por rodada. Faturas pendentes emitidas nos últimos 30 dias são reavaliadas após dez minutos quando a consulta retorna sem correspondência. Uma falha de comunicação ou de paginação provoca nova tentativa. A confirmação exige um recebimento único com o mesmo identificador, a chave da emissão, valor integral, horário entre emissão e consulta e data até o vencimento. Pagamentos de troca também devem obedecer às datas do ciclo. Divergências, devoluções associadas e pagamentos de faturas canceladas vão para conferência. O reenvio da mesma referência preserva a vigência e a auditoria anterior.

Use `--plano-solar` com a ação `listar-conferencia-pix` e `company` opcional para ver a fila, o motivo e a versão da fatura. Conclua a conferência pela confirmação manual já disponível ou pela ação `cancelar-fatura-em-conferencia` com `company`, `invoiceId` e `version`. Informe o operador responsável em `TONNI_SOLAR_PLAN_OPERATOR`. Use a consulta bancária de homologação antes de habilitar o processamento em produção.

#### Fichas da equipe de Energia Solar

A migração 40 → 41 acrescenta campos nas tabelas `energia_solar_convite` e `energia_solar_vinculo`. Registros anteriores continuam disponíveis com a ficha complementar em branco. As concessões existentes da web cobrem as colunas novas. As fichas e fotos usam as chaves de proteção de Energia Solar e ficam protegidas por empresa. Preserve o diretório de chaves no backup e na restauração, junto com as duas tabelas. O seletor de contexto usa vínculos ativos. Ao aceitar o convite, cada unidade selecionada recebe uma ficha inicial e a situação de acesso indicada no cadastro.

A web usa `/energia-solar/equipe/usuarios/novo` e `/energia-solar/equipe/usuarios/{id}/editar`. A API usa POST em `/energia-solar/api/v1/equipe/usuarios` para convite, GET e PUT em `/{id}` para ficha e GET em `/{id}/foto` para a imagem. As escritas exigem proteção antifalsificação. O PUT leva a versão do vínculo. O acesso administrativo é conferido na empresa e na unidade. As fichas e fotos são servidas com `Cache-Control: no-store`. Mantenha os corpos das requisições e respostas dessas rotas fora dos logs.

#### Responsável comercial das propostas de Energia Solar

Consulte `GET /energia-solar/api/v1/propostas/responsaveis?ordem={id}` com Operações e Financeiro. A resposta traz `suggested` com o responsável da oportunidade quando disponível e `people` com os nomes autorizados na filial. O técnico com essas permissões consulta a própria opção. Nos envios de prévia e gravação, `seller` aceita o identificador da conta. O UUID vazio retira o responsável. A omissão usa a sugestão na criação e conserva a escolha em revisões existentes.

Nome e cargo são armazenados no conteúdo versionado da proposta, sem alteração do esquema. Revisões anteriores sem responsável continuam legíveis. Os modelos de proposta de Energia Solar aceitam `{{vendedor.nome}}` e `{{vendedor.cargo}}` na prévia e na emissão. Os PDFs compartilhados são os arquivos já emitidos e preservam os dados da revisão de origem.

#### Assinatura de procuração em Energia Solar

A migração 41 → 42 adiciona `mandate_signer_id` e `mandate_signature` à tabela `energia_solar_revisao_documento_solar`. As permissões da web e do worker para a tabela cobrem as colunas novas. Preserve a tabela no backup do segmento. A exportação da empresa inclui o PDF original e o comprovante nas revisões com assinatura.

O POST autenticado em `/energia-solar/api/v1/documentos-tecnicos/{id}/procuracao/assinar` recebe `version`, `sha256` e `confirmed`. A consulta à revisão fornece `mandate.hashToSign` apenas à conta do responsável com atribuição e cadastro de engenheiro ativo na filial. A assinatura revalida no servidor o projeto, a habilitação, a versão e o hash. Repetir o mesmo envio devolve sucesso e preserva o registro original. A publicação valida novamente o SHA-256 do PDF, e a revisão assinada fica bloqueada para edição.

O GET em `/{id}/procuracao/comprovante` segue o mesmo escopo de acesso da documentação técnica. A procuração usa assinatura eletrônica interna com consentimento expresso e comprovante vinculado por SHA-256 ao PDF original. A aceitação pela distribuidora continua sujeita à homologação externa.

#### Painel comercial de Energia Solar

A Visão geral e `GET /energia-solar/api/v1/painel/comercial` usam a mesma consulta. O filtro `mes` recebe `AAAA-MM`, e `visao` recebe `meus` ou `equipe`. Consulte com Operações, Relatórios e o módulo Radar ativo na filial. A visão da equipe exige perfil Administrador. A API retorna as contagens, o funil, o ranking, a atividade recente e a série diária. Os valores monetários ficam disponíveis com Financeiro.

As datas usam o horário de Brasília. O primeiro evento efetivo de proposta conta a operação uma vez. A receita usa a confirmação de aceite e o preço da revisão aceita, incluindo o valor preservado nos eventos anteriores ao fluxo versionado. O pipeline usa a situação comercial vigente e a última proposta registrada. As respostas são privadas e a consulta é auditada. A entrega usa as tabelas anteriores do segmento.

#### Troca proporcional de plano em Energia Solar

A versão 39 acrescenta `upgrade_from_id`, `upgrade_terms` e `replaced_at` à tabela `energia_solar_plano_solar_fatura`. Aplique a migração do segmento ao `tonni_core` e atualize as concessões de inserção pela web e leitura pelo worker. As faturas anteriores conservam os valores e datas. A alteração da vigência continua reservada à conexão de faturamento.

A troca imediata usa a diferença positiva entre as mensalidades multiplicada pelos dias restantes e dividida pelos dias do ciclo. O arredondamento para centavos é feito ao final. O dia mostrado para pagamento usa o calendário de São Paulo. POST em `/previa` pode devolver `upgrade` com a fatura e a revisão de origem, as datas, as mensalidades e o cálculo. Para emitir essa cobrança em `/faturas`, envie `upgradeFrom`, `upgradeVersion` e `upgradeOn` com os dados da prévia junto dos campos da oferta. Quando os três campos estiverem ausentes, a fatura segue a regra mensal de contratação ou agendamento.

Confira o valor e a data do recebimento no extrato antes de usar `confirmar-pagamento`. A troca aceita recebimento na data da fatura e confirmação antes do fim do ciclo contratado. O Pix da troca deixa de aparecer após o vencimento. Se houver pagamento fora dessas condições, confira o caso com o faturamento antes de qualquer ajuste. A confirmação troca os módulos e preserva a data de fim do ciclo e os períodos seguintes já pagos. O histórico mantém a fatura de origem, o valor pago e a memória do cálculo.

#### Módulos e cupons de Energia Solar

A versão 38 cria `energia_solar_plano_solar_cupom` e `energia_solar_plano_solar_cupom_empresa`, grava os módulos nas ofertas e nas faturas e preserva os módulos das empresas que já existiam. Os módulos iniciais são `radar-comercial` e `comparacao-cenarios`. Para empresas cadastradas depois da migração, o módulo exige acesso por uma fatura confirmada vigente ou um cupom vigente. A concessão vale para a empresa e a permissão do usuário continua sendo verificada na filial. A conta web pode manter o contador de resgates, gravar o resgate e encerrar o acesso ao suspender a empresa. O worker lê o histórico necessário à exportação sem acesso ao código do cupom.

Na ferramenta `--plano-solar`, a ação `publicar-oferta` aceita `modules` com os códigos de módulo. Omitir o campo preserva a seleção anterior. Envie `[]` para removê-la de uma revisão. A fatura mantém os módulos da revisão em que foi emitida.

A ação `criar-cupom` recebe `coupon` com `campaign`, `modules`, `redeemThrough` em formato AAAA-MM-DD, `days` e `maxUses`. Informe o operador em `TONNI_SOLAR_PLAN_OPERATOR`. O código aparece somente no retorno da criação. Guarde-o em local privado durante a distribuição. A ação `listar-cupons` mostra as últimas cem campanhas e quantidades resgatadas. `desativar-cupom` recebe `couponId` e interrompe novos resgates. A vigência já concedida continua até a data exibida, salvo encerramento da empresa. O limite contabiliza os resgates confirmados e cada empresa usa o mesmo cupom uma única vez.

GET em `/energia-solar/api/v1/administracao/assinatura/modulos` lista a origem do acesso e o histórico. POST em `/energia-solar/api/v1/administracao/assinatura/cupons` recebe `code` e o cabeçalho antifalsificação. O reenvio de um resgate vigente devolve o mesmo benefício. As datas de vigência usam o calendário de São Paulo. O ZIP da empresa inclui as planilhas **Faturas da assinatura** e **Cupons da assinatura**.

### Radar e relatórios comerciais de Energia Solar

O radar consulta o funil e os registros de propostas no esquema existente. A API `/energia-solar/api/v1/relatorios/comercial` recebe `etapa`, `origem`, `responsavel`, `inicio`, `fim` e `p`. `formato=csv` ou `formato=pdf` exporta o recorte completo. A consulta exige Operações e Relatórios na filial. Valores dependem de Financeiro. Consultas e exportações ficam registradas na auditoria.

### Campanhas e modelos comerciais de Energia Solar

A versão 23 cria `energia_solar_material_comercial_solar`, `energia_solar_revisao_comercial_solar` e o vínculo opcional da oportunidade à revisão da campanha. Aplique com `--mysql-prepare`. As chaves compostas mantêm oportunidade, campanha e material na mesma empresa e filial. Há um rascunho ativo por material. O identificador de operação permite repetir a criação, e a versão protege edições e mudanças de situação concorrentes. O administrador publica, arquiva e restaura. As mudanças são auditadas.

A API `/energia-solar/api/v1/marketing` lista e grava materiais. `GET /{id}` retorna a revisão com histórico, `POST /previa` confere um rascunho e `POST /{id}/situacao` altera o estado. O CRM recebe `campaignRevision` no cadastro ou na edição e aceita `campanha` na consulta. A proposta grava o conteúdo da revisão escolhida. A prévia e o PDF emitido usam essa cópia mesmo depois que o modelo é arquivado. A publicação é interna à filial.

### Carteira de clientes de Locação

`GET /locacao/api/v1/clientes/carteira` aceita `q`, `situacao` com `ativos`, `arquivados` ou `todos`, `indicador` com `locacao-ativa`, `sem-telefone` ou `mes` e `p` para a página. Os indicadores usam a mesma busca e situação da listagem. `counts` retorna os totais por indicador antes da seleção e `total` mostra o tamanho do resultado selecionado. O campo `rented` fica nulo para quem tem Clientes sem Operações. O formato de `GET /locacao/api/v1/clientes` continua disponível para os consumidores das listas anteriores.

A busca de telefone considera somente números com 8 a 15 dígitos no cadastro e remove a pontuação para comparar um recorte de quatro ou mais dígitos. Os telefones de contatos arquivados saem da busca e da contagem de telefones válidos. A cidade e a UF vêm do mesmo endereço estruturado e ativo da filial.

A migração 40 → 41 acrescenta `rental_registered_at` a `locacao_cliente_unidade`. A data anterior vem do primeiro salvamento auditado na mesma empresa e filial quando o total de alterações na trilha corresponde à versão do vínculo. Fichas com histórico insuficiente ficam com data em aberto e continuam pesquisáveis. Os novos vínculos guardam a data na criação. A contagem do mês segue a data de Brasília.

### Disponibilidade e manutenção de Locação

A versão 14 cria `locacao_manutencao_acervo` no `tonni_core`. Aplique com `--mysql-prepare`. As chaves ligam o equipamento e, quando informada, a vistoria à mesma empresa e filial. O índice restringe a uma manutenção aberta por equipamento. A reserva, a retirada, a vistoria e a manutenção usam o bloqueio transacional da filial. A vistoria grava o encaminhamento na mesma transação que libera a linha da unidade vistoriada.

A API `/locacao/api/v1/disponibilidade` recebe `filial`, `equipamento`, `inicio`, `fim`, `quantidade` e `p`. O período inclui o início e exclui a data de devolução. Reservas com retirada registrada e prazo vencido continuam ocupadas até a liberação da vistoria. A manutenção bloqueia a partir da entrada até a liberação efetiva. A previsão aparece na ficha.

A API `/locacao/api/v1/manutencao` lista, mantém e consulta as fichas. `GET /{id}/previa-liberacao` consulta a data de liberação e `POST /{id}/situacao` registra liberação ou cancelamento. A criação usa identificador de operação e as mudanças exigem a versão vigente. O cadastro, a edição, o encaminhamento, a liberação e o cancelamento são auditados.

### Tabela de preços e orçamentos de Locação

Na carteira **Orçamentos de locação**, busque pelo código da proposta, pelo cliente, pelo título, pela obra ou pelo nome ou código do equipamento gravado na proposta. **Pendentes** reúne rascunhos e propostas apresentadas. **Finalizados** inclui propostas aprovadas, recusadas e com reserva confirmada ou cancelada. Use a situação **Arquivado** para consultar os arquivados. Os contadores usam a busca antes da paginação e cada atalho abre o grupo correspondente. Ao abrir uma ficha ou editar um rascunho, **Voltar** devolve o mesmo recorte.

A consulta exige **Operações** e **Financeiro** na filial. O técnico acessa seus orçamentos avulsos e aqueles vinculados às ordens atribuídas a ele. `GET /locacao/api/v1/orcamentos` aceita `q`, `situacao` e `p` e devolve a página com as contagens `counts.pending` e `counts.finished`.

No orçamento novo ou em um rascunho sem ordem de origem, use **Cadastrar cliente** ao lado da seleção de cliente. A instância web guarda os campos por até 20 minutos, no contexto do mesmo usuário, empresa e filial. A ficha de cliente abre em página inteira. Ao salvar, o cliente ativo fica selecionado. **Cancelar** volta com a seleção anterior. Equipamentos, período, frete, desconto, solicitação fiscal, observações e a origem da navegação são preservados. A gravação da ficha do cliente e a do orçamento ocorrem nas ações de salvar de cada formulário.

O atalho exige **Operações**, **Financeiro** e **Clientes** na filial. O cadastro reaproveita a ficha ativa correspondente e preserva os contatos e endereços existentes. Para propostas originadas em ordens, a seleção segue o cliente da ordem. Em uma edição, a versão é conferida ao abrir o cadastro, ao salvar o cliente e ao voltar. Se a versão mudar, abra o orçamento atualizado para continuar.

A versão 15 cria `locacao_tarifa_locacao` e `locacao_orcamento_locacao`. Aplique com `--mysql-prepare`. A tarifa tem vigência única por equipamento e filial. O orçamento mantém a ficha local do cliente, a composição por equipamento, as versões das tarifas, o frete, o desconto e o total. As chaves compostas limitam os vínculos à empresa e à filial. O campo de nota fiscal registra a solicitação para o fluxo fiscal aplicável.

As APIs `/locacao/api/v1/tabela-precos` e `/locacao/api/v1/orcamentos` usam Operações e Financeiro. As gravações e mudanças de situação usam a versão vigente. A chave de criação permite reenviar a mesma requisição. O orçamento aceita `PricingProof` da prévia para detectar mudança de valores antes da gravação. O PDF é autenticado e sua consulta é auditada.

`GET /locacao/api/v1/orcamentos/{id}/conversao` consulta conflitos. `POST` na mesma rota revalida sob o bloqueio da filial, vincula a operação e registra as etapas liberadas. A configuração da empresa continua exigindo campos e aprovações internos. A reserva usa os itens e as datas aprovados. O valor de origem é preservado no orçamento, na etapa operacional e no acerto. As operações anteriores sem orçamento vinculado seguem o fluxo de etapas existente.


### Abertura assistida de locação

Na carteira **Locações**, use **Nova locação** para abrir a ficha em página inteira. O acesso exige perfil **Administrador** e permissões de **Operações** e **Financeiro** na filial. **Cadastrar cliente** exige também **Clientes** e abre a mesma ficha usada no cadastro geral. Salvar seleciona o cliente. Cancelar recupera a seleção anterior. O rascunho de abertura fica disponível por até 20 minutos no mesmo contexto.

Preencha cliente, equipamentos, período, local da obra ou entrega, vencimento e responsável pelo aceite. Registre o frete, o desconto, a solicitação de nota fiscal e o número do contrato quando se aplicarem. Se o número ficar em branco, o contrato usa o número da ordem. A ficha usa as tarifas vigentes ou o valor total negociado. O valor negociado é distribuído entre os equipamentos na proporção das tarifas disponíveis quando todos têm tarifa, ou em partes iguais, com ajuste dos centavos na última linha. O orçamento guarda a composição e leva o vencimento acordado ao acerto financeiro.

Selecione **Não agendada**, **Agendada** ou **Entregue**. A entrega agendada exige data, horário e responsável. A entrega já realizada também exige o nome de quem recebeu. **Conferir locação** calcula os valores e verifica disponibilidade antes da gravação. **Criar locação** registra o aceite e usa os fluxos da ordem, orçamento, reserva, contrato e entrega. O reenvio da mesma confirmação recupera o resultado já gravado.

A configuração da filial pode exigir aprovações, outros campos ou evidências. A abertura registra as etapas liberadas e a ficha da ordem indica a próxima ação. Depois de concluir o contrato, abra **Retiradas e saídas** para retomar uma entrega já realizada. A etapa recupera do orçamento o tipo, a data, o horário, o endereço, o responsável e o recebedor. Confira os dados, anexe o comprovante exigido e registre a etapa. Quando a filial exige aprovação da saída, o aprovador decide na ficha da ordem. A confirmação grava a entrega no período original, arquiva o comprovante na ordem e libera a devolução. A lista de saídas permite localizar o registro pelo tipo **Entrega na obra** e pela data informada. Para entregas programadas, a agenda usa os dados do orçamento e sugere uma data vigente.

A API usa `POST /locacao/api/v1/locacoes/abertura/previa` e `POST /locacao/api/v1/locacoes/abertura`. A confirmação exige a chave da operação, o aceite e a prova dos valores retornada pela prévia.

### Carteira de reservas de Locação

A versão 16 cria `locacao_reserva_carteira` e `locacao_reserva_carteira_item`. Aplique com `--mysql-prepare`. A carga inicial cria uma ficha por operação com registros na tabela de reservas e guarda os códigos de equipamento já registrados. O vínculo com o acervo é preenchido quando o código existe na mesma filial. O calendário continua lendo as linhas ativas da reserva operacional e inclui os bloqueios provisórios cuja validade está vigente.

`/locacao/api/v1/reservas` lista, grava e consulta as fichas. `POST /previa` consulta um formulário ainda em edição. `GET /{id}/disponibilidade` verifica a ficha gravada. `POST /{id}/bloqueio` e `POST /{id}/confirmacao` revalidam o acervo, outras reservas e a manutenção com o bloqueio da filial. Em `/{id}/cancelamento`, `GET` mostra o impacto e `POST` registra a decisão. A criação e os reenvios usam a chave de operação e a versão, conforme a ação. O vencimento é calculado na leitura com a data de Brasília.

O orçamento mantém o vínculo quando a reserva é confirmada pelo fluxo anterior. O bloqueio e a confirmação compartilham a mesma transação de disponibilidade. Antes do contrato, o cancelamento desativa as linhas operacionais e arquiva a operação na mesma gravação. A auditoria registra criação, edição, vínculo, bloqueio, confirmação e cancelamento.

### Alterações de contrato de Locação

A versão 17 cria `locacao_alteracao_contrato_locacao`. Aplique com `--mysql-prepare` para migrar o esquema e conceder à conta web acesso à tabela. As chaves vinculam a alteração ao contrato e à ficha de reserva da mesma empresa e filial. O serviço de aplicação atende às páginas Razor e à API `/locacao/api/v1/prorrogacoes`.

A confirmação revalida a versão, a data anterior, as aprovações e os bloqueios de acervo sob a mesma trava de filial usada pelas reservas. A prorrogação muda a data nas linhas ativas e na ficha da reserva, com acréscimo separado no acerto. Eventos e PDFs do contrato original continuam consultáveis. Antes da retirada, o cancelamento libera as linhas, cancela a reserva e arquiva a operação na mesma transação. Alterações confirmadas ficam no histórico com o responsável, o motivo, a data, a hora e a contagem das unidades afetadas.

### Catálogo público de Locação

A versão 18 cria `locacao_catalogo_publicacao`, `locacao_catalogo_equipamento` e `locacao_catalogo_solicitacao`. Use `--mysql-prepare` para criar as tabelas e aplicar as concessões da conta web. A publicação é única por filial. As chaves compostas vinculam fichas, solicitações, cliente selecionado e orçamento à empresa e filial. A operação web usa as mesmas tabelas de tarifas, acervo, manutenção e reservas que a carteira de locação.

O catálogo público em `/locacao/catalogo/{chave}` exige publicação e filial ativas. A consulta recupera somente os equipamentos ativos marcados como visíveis. A prévia do visitante vale por 20 minutos. O envio revalida a versão, o preço e a disponibilidade sob a trava de filial e devolve o mesmo protocolo em caso de repetição do envio. A estimativa é o subtotal da locação. O orçamento preparado pela equipe usa a tabela vigente e inclui o frete sugerido.

A API autenticada `/locacao/api/v1/catalogo-publico` administra as fichas, a publicação e a fila. A conversão de solicitação em rascunho usa a prévia financeira, seleciona um cliente já cadastrado e preserva a referência ao pedido. O telefone fica no atendimento restrito à filial. As observações seguem para o orçamento. A auditoria registra consulta de detalhes, decisões e mudanças de publicação.

A migração de Locação 27 → 28 cria `locacao_catalogo_apresentacao`, vinculada à publicação por empresa e filial. Aplique `--migrate` com `TONNI_PRODUCT=locacao` e conceda `SELECT, INSERT, UPDATE` à conta web. O provisionador local aplica a concessão. Inclua a tabela no backup do segmento. Ela conserva os dados e as imagens do rascunho e da revisão publicada. A API autenticada usa `GET` e `PUT` em `/locacao/api/v1/catalogo-publico/apresentacao`. Para enviar foto, use `multipart/form-data` com o JSON em `dados` e a imagem em `foto`. Confirme a publicação com a versão do rascunho em `storefrontVersion`.

### Categorias do acervo de Locação

A migração 28 → 29 cria `locacao_categoria_acervo` e associa as categorias existentes aos equipamentos de cada filial por `asset_category_id` em `locacao_perfil_acervo_locacao`. Aplique `--migrate` com `TONNI_PRODUCT=locacao` e conceda `SELECT, INSERT, UPDATE` à conta web sobre a nova tabela. Inclua a tabela no backup de Locação. A API fica em `/locacao/api/v1/ajustes/categorias-acervo`. A consulta aceita `q`, `arquivados`, `p` e `tamanho`. Cadastro pode repetir o identificador `operation` com os mesmos dados. A edição e a alteração de situação exigem `version`. Uma mudança de nome atualiza a revisão das fichas associadas para impedir o envio de uma categoria desatualizada.

### Locais e galpões de Locação

A migração 29 → 30 cria `locacao_local_operacional`. Aplique `--migrate` com `TONNI_PRODUCT=locacao` e conceda `SELECT, INSERT, UPDATE` à conta web sobre a tabela. Inclua a tabela no backup de Locação. O cadastro fica em `/locacao/api/v1/ajustes/locais-e-galpoes` e exige Administrador com Operações na filial. O detalhe da ordem e a fila de campo fornecem as opções permitidas em `rentalLocations`. Envie a propriedade `choice` selecionada no campo `__local_operacional_opcao` das prévias e registros de saída ou devolução. A confirmação e a aprovação validam a filial, o uso e a versão. O evento conserva o nome e o endereço confirmados, inclusive para gerar documentos após uma alteração do cadastro.

### Categorias financeiras de Locação

A migração 30 → 31 cria `locacao_categoria_financeira` e adiciona `financial_category_id` opcional a `locacao_caixa_lancamento`, com chave da empresa e filial. Aplique `--migrate` com `TONNI_PRODUCT=locacao` e conceda `SELECT, INSERT, UPDATE` à conta web sobre a nova tabela. Inclua a tabela no backup de Locação. Os lançamentos anteriores continuam com a categoria originalmente registrada.

A API de manutenção fica em `/locacao/api/v1/ajustes/categorias-financeiras` e exige Administrador com Financeiro na filial. Financeiro pode consultar as opções para filtros em `/opcoes`. O cadastro do movimento em `/locacao/api/v1/caixa` aceita `financialCategoryId` para a categoria da filial ou `category` para a categoria padrão. No extrato, `categoria` aceita o identificador da categoria da filial ou o rótulo padrão. A data e o filtro do extrato valem também no CSV e PDF. As exportações do DRE usam o nome atual dos cadastros para agrupar a receita e a despesa por competência.

### Encargos financeiros de Locação

A migração 31 → 32 cria `locacao_regra_encargo_locacao`, acrescenta a regra capturada e o saldo de encargos após quitação do principal nos recebíveis e nas parcelas, e acrescenta os três componentes à baixa. Aplique `--migrate` com `TONNI_PRODUCT=locacao` após o backup e conceda `SELECT`, `INSERT` e `UPDATE` sobre a nova tabela à conta web. O provisionador local aplica essa concessão. Inclua a tabela no backup do segmento. Recebíveis anteriores à configuração e títulos gerados na recuperação de ordens antigas conservam as condições originais.

`GET` e `PUT /locacao/api/v1/ajustes/encargos-financeiros` exigem Administrador com Financeiro. Envie `penaltyRate`, `monthlyInterestRate` e `version` na gravação. Os campos `chargeTerms`, `charges` e `allocation` aparecem na API de recebíveis quando a cobrança tem regra capturada. A multa é calculada uma vez sobre o principal em aberto. Os juros simples usam o saldo principal de cada intervalo, a taxa mensal e dias corridos sobre uma base de 30 dias. A data de uma nova baixa deve ser igual ou posterior à do último movimento da parcela. O estorno restaura os componentes na data do caixa. O extrato registra o valor efetivo, e a inadimplência inclui o saldo atualizado. Faturamento por competência e previsões continuam baseados no principal.

### Importações por CSV em Locação

A migração 32 → 33 cria `locacao_importacao_csv_locacao`. Aplique `--migrate` com `TONNI_PRODUCT=locacao` após o backup. Conceda `SELECT` e `INSERT` sobre a nova tabela à conta web, conforme o provisionador local. O histórico contém o protocolo da filial, o responsável, os totais e os identificadores dos registros por linha. Inclua a tabela no backup de Locação. O CSV original é usado na prévia e fica fora da tabela de histórico.

A API `/locacao/api/v1/ajustes/importacoes` informa os tipos autorizados em `GET /tipos`. Use `GET /modelo/{tipo}` e `POST /previa/{tipo}` com um único arquivo multipart. `POST /confirmar` recebe `token` da prévia. O token tem validade de 30 minutos e pertence ao mesmo usuário, empresa e filial. A confirmação relê os cadastros, registra o lote em uma transação e devolve o mesmo protocolo se a mesma confirmação for reenviada. `GET /historico` aceita `tipo` e `p`. `GET /historico/{id}` inclui o resultado de cada linha. O acesso exige Administrador e revalida a permissão do cadastro na filial.

### Relatórios agendados de Locação

A migração 33 → 34 cria `locacao_relatorio_agendado` e `locacao_relatorio_agendado_execucao`. Aplique `--migrate` com `TONNI_PRODUCT=locacao` após o backup. A web consulta as execuções e mantém os agendamentos. O worker consulta e avança agendamentos, registra execuções e inclui tarefas na fila. Use as concessões por tabela e por coluna do provisionador de Locação. Inclua as duas tabelas e `locacao_fila` na mesma cópia de segurança.

A migração 37 → 38 acrescenta `selection_json` para guardar os filtros dos novos relatórios. Os agendamentos anteriores mantêm suas opções. O worker também precisa consultar contas de caixa, parcelas e pagamentos a fornecedores e as colunas de identificação da compra usadas na origem da despesa. Aplique as concessões correspondentes do provisionador ao atualizar a instância.

`/locacao/api/v1/ajustes/relatorios-agendados` lista e cadastra os agendamentos. `GET /opcoes` mostra visões, equipamentos e destinatários permitidos. `POST /previa` calcula a primeira data e o período. Em `POST`, `operation` permite repetir a mesma criação com segurança. `PUT /{id}` e `PUT /{id}/situacao` exigem a revisão atual. `GET /{id}` inclui o histórico paginado. Envie `time` em `HH:mm:ss`, com segundos zero, na hora de Brasília. Para frequência semanal, `day` usa domingo 0 a sábado 6. No mensal, `day` aceita 1 a 31. A API aceita `pdf` e `csv`.

O objeto opcional `selection` aceita `search`, `movement`, `category` e `cashAccount` em `extrato-financeiro`. O valor `00000000-0000-0000-0000-000000000000` seleciona a Conta principal. Em `parcelas-receber` e `parcelas-pagar`, use `search` e `titleStatus`. Em `parcelas-receber`, também é possível usar `client` com o identificador do cliente na filial. `GET /opcoes` informa as contas, categorias e clientes acessíveis. `indicadores` usa a filial do agendamento. A consulta consolidada continua nos Indicadores gerais.

As visões operacionais `locacoes-iniciadas`, `produtos-mais-locados`, `tempo-medio` e `atrasos-devolucao` aceitam consulta e agendamento por período. Os valores de itens no ranking exigem Financeiro para o responsável e o destinatário. A posição atual `ocupacao-frota` é consultada e exportada em `/locacao/api/v1/relatorios/locacao`, com acesso administrativo de Relatórios e Operações. Nessas consultas, `ocupacao-frota` usa a data corrente de Brasília e as demais visões aceitam `inicio` e `fim`. A atualização aproveita o esquema 38 e acrescenta ao worker as permissões de leitura das colunas de categoria no provisionador.

Com Relatórios e Financeiro, a API e o agendamento aceitam `consolidado-financeiro`, `receitas-detalhadas`, `despesas-detalhadas` e `fechamento-mensal`. A seleção de receitas recebe `search`, `movement`, `category`, `cashAccount` e `client`. A de despesas aceita `search` e `titleStatus`. A consulta do fechamento utiliza os saldos do registro preservado e pode listar várias revisões da mesma competência. O provisionador concede ao worker a leitura das colunas de identificação, situação e saldo preservado da tabela `locacao_caixa_fechamento` no esquema 38.

Em `/locacao/api/v1/relatorios/locacao?visao=fluxo-projetado`, `horizonte` aceita 30, 60 ou 90 e assume 30 quando omitido. O período começa na data de Brasília e inclui os vencimentos até o dia que encerra o horizonte. A projeção calcula a partir do saldo atual e recorta parcelas futuras e vencidas separadamente. A consulta e a exportação usam Relatórios e Financeiro.

As visões `clientes-mais-ativos`, `clientes-inativos`, `receita-por-cliente` e `curva-abc-clientes` aceitam `q` na consulta e `selection.search` no agendamento. Para consultar apenas uma classe ABC, use `classe` ou `selection.customerClass`, com A, B ou C. A curva conserva a base financeira completa da filial. A receita baseada em baixas e estornos exige Relatórios e Financeiro. Atividade exige Relatórios e Operações, com acesso administrativo para a visão de inativos. O cálculo da inatividade considera o fim do recorte até a data corrente de Brasília. Os quatro relatórios reaproveitam os cadastros, ordens e movimentos existentes no esquema 38.

As visões `receita-por-produto` e `receita-por-categoria` exigem Relatórios e Financeiro. Use `q` na consulta e `selection.search` no agendamento. O cálculo usa o sinal de cada baixa ou estorno e preserva os centavos do movimento. Com orçamento aprovado compatível com o acervo registrado, o desconto é distribuído proporcionalmente aos subtotais dos itens. O frete e o excedente do acerto têm parcelas próprias. Uma redução do valor final é distribuída na mesma proporção dos componentes comprovados. Na ausência de orçamento, o valor da locação registrado no acerto pode ser atribuído a um único produto ou a uma única categoria quando o acervo permite essa identificação. O principal sem base, os encargos e as entradas avulsas ficam em separado. Nenhuma tabela adicional é necessária no esquema 38.

`/locacao/api/v1/relatorios/locacao?visao=semanal-gerencial` consulta a última semana completa de Brasília por padrão. Os filtros `inicio` e `fim` permitem outro período de até 366 dias. O agrupamento usa segunda a domingo e recorta as semanas nas datas informadas. As saídas e devoluções usam a data efetiva. O caixa segue os movimentos e estornos da filial e exige perfil administrador com Financeiro. Ao agendar para segunda-feira, o recorte cobre a semana completa anterior. Em outros dias, os sete dias do agendamento podem ocupar partes de duas semanas.

A migração 38 → 39 cria `locacao_relatorio_favorito`. Após o backup, aplique `--migrate` para Locação e as concessões `SELECT, INSERT, DELETE` à conta web pelo provisionador. Inclua a tabela na cópia de segurança do produto. `GET /locacao/api/v1/relatorios/locacao/favoritos` lista as chaves de visão da conta na filial em uso. `PUT /locacao/api/v1/relatorios/locacao/favoritos/{visao}` recebe `{"favorito":true}` ou `{"favorito":false}` e exige o cabeçalho `X-Tonni-CSRF`. Visões sem a permissão atual ficam fora da lista.

O DRE por competência mantém a origem das receitas e despesas e mostra a conciliação do resultado líquido com os investimentos de acervo, lançamentos fora do resultado e ajustes sem caixa. Para compras mistas, o investimento usa a quantidade efetivamente recebida dos itens marcados para incorporação ao acervo, ao preço unitário do item. O saldo segue a classificação do título. A margem bruta usa o resultado bruto sobre a receita operacional líquida quando positiva. O EBITDA adiciona ao resultado operacional a depreciação e a amortização incluídas nos custos ou despesas. Os valores são os registros gerenciais da filial e os juros de mora reconhecidos apenas no caixa seguem nos relatórios de recebimento. [Referência conceitual do LAJIDA e do LAJIR](https://conteudo.cvm.gov.br/legislacao/resolucoes/resol156.html)

A migração 39 → 40 adiciona `dre_line` a `locacao_categoria_financeira` e `locacao_conta_pagar` e cria `locacao_dre_ajuste`. O provisionador concede `SELECT, INSERT, UPDATE` à web no cadastro dos ajustes e `SELECT` ao worker. Para compras mistas, o worker recebe leitura de `company_id`, `branch_id`, `purchase_id`, `add_to_acervo`, `received` e `unit_price` em `locacao_compra_locacao_item`. Inclua a tabela de ajustes no backup do segmento.

Use `dreLine` nos formulários JSON de categorias financeiras e contas a pagar. `PUT /locacao/api/v1/contas-a-pagar/{id}/classificacao-dre` recebe `version` e `dreLine` para reclassificar inclusive títulos já pagos. Receitas e despesas aceitam as chaves da classe `RentalDreLines` específicas do tipo. A ausência de classificação conserva os valores anteriores e identifica as despesas genéricas para revisão. `/locacao/api/v1/relatorios/locacao/ajustes-dre` lista ou grava ajustes. Envie `operation`, `day`, `kind`, `direct`, `description` e `amount`. Edição e arquivamento usam `version`. O worker usa o mesmo DRE para exportação agendada.

A fila separa a programação da execução do envio. A próxima data é gravada junto com a execução atual. Se o worker ficar parado além de um ciclo, ele trata a ocorrência pendente e programa a próxima data futura. A execução revalida o responsável, o destinatário e a revisão antes de gerar o arquivo de até 4 MB. Uma revisão substituída fica sem envio. Falhas temporárias de transporte seguem a política de retentativas da fila. Cada execução usa um `Message-ID` estável. Uma interrupção entre a aceitação SMTP e a gravação do resultado pode exigir conferência no provedor. Use `Tonni:Smtp:PickupDirectory` em Desenvolvimento ou o host SMTP do piloto em homologação.

### Google Calendar em Locação

A migração 36 → 37 cria `locacao_agenda_google_locacao` e `locacao_agenda_google_evento`. Após o backup, execute `--migrate` em Locação e aplique as concessões do provisionador. A web mantém a configuração e consulta o estado de sincronização. O worker grava o resultado e lê os campos de identificação, estado e horário da entrega. Inclua as tabelas de sincronização e `locacao_fila` nas cópias de segurança.

O operador associa cada filial a uma agenda secundária dedicada. No Google Calendar, conceda à conta de serviço permissão de edição dessa agenda. Habilite a API Google Calendar e reserve no worker um arquivo JSON da conta de serviço. A integração usa o escopo `calendar.events`. [Compartilhamento de agendas](https://developers.google.com/workspace/calendar/api/concepts/sharing) · [Autenticação servidor a servidor](https://developers.google.com/identity/protocols/oauth2/service-account)

Configure `Tonni:RentalCalendar:Branches:{filialSemHifens}:CalendarId` na web e no worker, e `Tonni:RentalCalendar:Branches:{filialSemHifens}:ServiceAccountFile` apenas no worker. Os nomes equivalentes no ambiente usam `__` como separador. O arquivo deve estar fora do repositório e acessível ao processo do worker. Reinicie o worker ao rotacionar o arquivo da credencial. Cada calendário pertence a uma única filial. Se o identificador do servidor divergir de uma configuração ativa, as tarefas dessa integração aguardam revisão da configuração.

`GET /locacao/api/v1/ajustes/google-calendar` consulta destino, situação e tarefas recentes. `PUT` na mesma rota recebe `enabled` e `version`. `POST /sincronizar` enfileira a conferência. As três ações exigem administrador com Operações na filial atual. O portal identifica a situação da fila. Ativar ou pausar registra auditoria.

As tarefas de evento levam identificador interno e revisão da conexão. O worker revalida a filial, calcula o evento pela reserva ou pela agenda de entregas e usa um identificador estável. Para atualizar ou retirar um compromisso, primeiro confere o identificador de origem do Tonni no Google. Reenvios reutilizam o mesmo compromisso. Uma nova geração permite publicar novamente após remoção. O envio usa protocolo e datas, sem convidados, endereço da obra ou dados de contato. Reservas de dia inteiro usam o encerramento exclusivo do período. As entregas usam o horário agendado e duração de uma hora. [Eventos do Google Calendar](https://developers.google.com/workspace/calendar/api/v3/reference/events)

A integração envia de Tonni para Google Calendar. Reagendamentos devem começar no Tonni. A conferência manual verifica eventos já publicados e inclui compromissos em andamento ou futuros. A pausa conserva os eventos externos. Em caso de falha transitória, a fila aplica as retentativas padrão. Para o teste integrado de `RentalCalendarTests.cs`, configure `TONNI_TEST_CALENDAR_DATABASE` com a conexão administrativa de testes. O cenário usa agenda simulada e desfaz a transação.

### Encerramento da conta de Locação

A migração 43 → 44 adiciona `rental_closed_at` a `locacao_empresa` e cria `locacao_encerramento_conta`, vinculada à matriz por empresa e unidade. Execute `--migrate` para `TONNI_PRODUCT=locacao` e reaplique as permissões de implantação. A conta web usa `SELECT, INSERT, UPDATE` na tabela de pedidos. O worker tem `SELECT` e atualização das colunas `completed_at` e `version` nessa tabela e atualiza somente `rental_closed_at` na tabela de empresa. Inclua a tabela no backup de Locação.

`GET /locacao/api/v1/ajustes/encerramento` consulta o pedido vigente e os últimos 20 pedidos. `POST /locacao/api/v1/ajustes/encerramento` recebe `company`, `branch`, `operation` e `confirmation` com o texto `ENCERRAR`. Reenvios com a mesma operação e autor recuperam o pedido original. `POST /locacao/api/v1/ajustes/encerramento/desistir` recebe `company`, `branch`, `id` e `version`. As duas ações exigem sessão na matriz e proteção antifalsificação.

A tarefa `locacao.encerrar_conta` fica disponível na fila após 30 dias. O worker confere o pedido e a empresa dentro da transação e registra horário e auditoria. A desistência torna a tarefa anterior sem efeito. A empresa encerrada sai da seleção de contexto e das rotinas agendadas. Sessões existentes perdem o acesso àquela empresa, o catálogo público é desativado e a equipe de faturamento preserva o acesso administrativo às faturas já emitidas. O histórico operacional continua armazenado.

### Meu plano de Locação

A migração 35 → 36 cria `locacao_meu_plano`, `locacao_meu_plano_fatura` e `locacao_meu_plano_pagamento`. Execute `--migrate` com `TONNI_PRODUCT=locacao` após o backup. A conta web precisa somente de `SELECT` nas três tabelas novas. A cópia de segurança de Locação deve incluir as tabelas e o chaveiro do segmento. Empresas sem configuração começam com a carteira vazia.

`GET /locacao/api/v1/ajustes/meu-plano` lista as faturas da empresa com os filtros `q`, `situacao` e `p`. `GET /locacao/api/v1/ajustes/meu-plano/{id}` traz a ficha e os pagamentos, com o código Pix quando houver saldo e configuração. A autorização exige administrador financeiro na matriz. Leituras de fatura e do Pix ficam na auditoria. As movimentações da assinatura pertencem ao faturamento Tonni e ficam separadas do financeiro operacional de Locação.

O operador de faturamento usa `dotnet Tonni.Worker.dll --plano-locacao` com `TONNI_PLAN_INPUT` apontando para o JSON da operação, `TONNI_PLAN_OPERATOR` identificando o operador e `TONNI_PLAN_DATABASE` com a conexão administrativa autorizada de Locação. A conexão usa as permissões de leitura e gravação das três tabelas e permite bloquear a empresa em transação. Use o mesmo `TONNI_KEY_DIRECTORY` do portal. O arquivo tem `action` e `company` em todas as ações. As demais propriedades seguem a tabela.

| Ação | Dados |
|---|---|
| `configurar` | `plan` com `name`, `startsOn`, `endsOn` opcional e `version`. Use revisão zero para a primeira configuração. |
| `emitir` | `invoice` com `reference`, `period` no primeiro dia da competência, `dueOn` e `amount`. Uma referência com os mesmos dados recupera a mesma fatura. |
| `consultar-fatura` | `invoiceId`. Retorna a revisão e as referências dos pagamentos para as próximas ações. |
| `receber` | `invoiceId` e `payment` com `reference`, `paidOn`, `amount`, `method` e `version`. Registre após confirmar o crédito. |
| `estornar` | `invoiceId`, `paymentId`, `version` e `reason`. A confirmação anterior permanece no histórico. |
| `cancelar` | `invoiceId`, `version` e `reason`. Disponível para faturas sem recebimentos ativos. |

Use datas em `AAAA-MM-DD` no JSON. Para emitir com Pix, configure `TONNI_PLAN_PIX_TYPE`, `TONNI_PLAN_PIX_KEY`, `TONNI_PLAN_PIX_RECEIVER` e `TONNI_PLAN_PIX_CITY` no ambiente autorizado. A chave fica protegida no registro da fatura. Se o recebedor mudar, as novas emissões capturam a nova configuração. O código é estático e acompanha o saldo exibido no portal. Em caso de substituição, a equipe deve conferir no banco qualquer transferência feita com uma cópia anterior. A integração com um provedor para confirmação automática depende de homologação.

Para executar os casos administrativos de `RentalPlanTests.cs`, defina `TONNI_TEST_BILLING_DATABASE` com a conexão gravável do ambiente de testes. Os cenários revertem as transações ao final. O teste HTTP da carteira usa a conta web com acesso de leitura às três tabelas.

### Módulos de Locação

A migração 34 → 35 cria `locacao_modulo_locacao`. Use `--migrate` com `TONNI_PRODUCT=locacao` após a cópia de segurança. Conceda `SELECT`, `INSERT` e `UPDATE` à conta web e `SELECT` ao worker nessa tabela, conforme o provisionador. Inclua a tabela na cópia de segurança do segmento. A ausência de uma configuração equivale à situação ativa na revisão zero.

`GET /locacao/api/v1/ajustes/modulos` apresenta as situações e as dependências da filial. `PUT /locacao/api/v1/ajustes/modulos/{chave}` recebe `enabled` e `version`. Os dois exigem acesso administrativo à matriz e à filial em uso. As chaves são `catalogo-publico`, `compras`, `lembretes`, `importacoes` e `relatorios-agendados`. As escritas opcionais e a alteração de situação usam o mesmo bloqueio da filial. O acesso direto a um recurso desativado recebe HTTP 403. O endereço público do catálogo usa HTTP 404 quando indisponível.

Conclua as pendências indicadas na tela antes de desativar. O worker revalida a situação do módulo antes de processar lembretes e agendamentos. A auditoria da filial registra quem ativou ou desativou cada recurso. Na reativação, revise separadamente a publicação do catálogo e a situação dos agendamentos.

### Agenda de entregas e saídas de Locação

A versão 19 cria `locacao_agenda_entrega_locacao`. Use `--mysql-prepare` para criar a tabela e conceder o acesso à conta web. A agenda se vincula à ordem e à reserva por empresa e filial. Ao confirmar a entrega, a agenda aponta para o evento da etapa na mesma transação. As gravações usam a trava de filial das reservas e o reagendamento atualiza a versão da ordem usada no modo de campo.

A API `/locacao/api/v1/entregas` lista e agenda entregas. A prévia e a conclusão validam o tipo da saída e os equipamentos da reserva. Confirmações com arquivo passam pela validação de tipo e tamanho da etapa. A guarda e o download do comprovante usam o mesmo vínculo de acesso da ordem. O PDF emitido conserva o evento de origem. O cancelamento anterior à retirada cancela também a agenda pendente quando o contrato é cancelado.

### Devolução e vistoria de Locação

A versão 20 acrescenta `locacao_devolucao_unidade_locacao`. Aplique com `--mysql-prepare`. As chaves compostas ligam a reserva individual e os eventos de devolução e vistoria à mesma empresa, filial e ordem. O registro guarda a data recebida e o prazo contratual usados no cálculo. Em devoluções anteriores sem códigos, os vínculos são registrados ao identificar as unidades na vistoria. A destinação e a liberação de cada unidade usam a mesma transação e a mesma trava de filial das reservas. O pedido de aprovação conserva a unidade, o evento de origem e a versão para revalidação na decisão.

`GET /locacao/api/v1/devolucoes/{id}` consulta as unidades e os registros acessíveis para a ordem. `POST /locacao/api/v1/devolucoes/{id}/previa` e `POST /locacao/api/v1/vistorias/{id}/previa` validam a versão e os campos antes do registro. A gravação usa o endpoint de etapas. A foto e os PDFs usam as permissões da ordem. O acerto conserva o valor da origem e registra ajustes de devolução com motivo e permissão financeira.

### Recebíveis de Locação

A versão 21 cria `locacao_conta_receber`, `locacao_conta_receber_parcela` e `locacao_conta_receber_baixa` em `tonni_core`. Aplique com `--mysql-prepare`. A chave da cobrança por empresa, filial e ordem é única. As chaves compostas conservam o vínculo com o evento de acerto, o cliente, a parcela e a baixa original. A operação de acerto e a cobrança positiva são persistidas na mesma transação. Ordens anteriores registram o título quando o administrador confirma a importação na etapa de acerto.

`POST /locacao/api/v1/contas-a-receber/ordem/{id}/previa` confere a versão da ordem e calcula o saldo. A carteira autenticada fica em `/locacao/api/v1/contas-a-receber`, com rotas de parcelas, baixas, estorno e recibo. As alterações usam versão e trava de filial. Baixas e estornos usam identificador de operação e ficam disponíveis para o extrato por data efetiva do lançamento. O relatório geral considera recebíveis pela emissão, ordens anteriores sem título pelo encerramento e o recebido líquido pelas baixas e estornos.

Em **Parcelas e recebimentos**, os cartões **A receber no mês** e **Vencidas** mostram quantidade de parcelas e saldo principal. O primeiro usa o mês de vencimento selecionado e o segundo reúne as vencidas em todos os meses. Os dois mantêm a busca e o cliente quando abrir o recorte. As abas **Pendentes** e **Pagas** mantêm o período. Uma parcela com encargos ainda abertos continua pendente e pode aparecer com saldo principal zero. Use **Inadimplência** para consultar os encargos por faixa.

Busque por cliente, cobrança, contrato ou nome e código do equipamento vinculado à reserva ou à ordem. Ordene por vencimento, pagamento mais recente, emissão mais recente, cliente ou valor da parcela. A ordenação por pagamento considera baixas ativas. **Exportar CSV** e **Exportar PDF** usam todos os resultados do mesmo recorte. Abra uma parcela pela lista para ver a cobrança, os recebimentos e os estornos. Financeiro é exigido na consulta e na exportação.

O resumo é devolvido por `GET /locacao/api/v1/contas-a-receber/resumo`, com `mes` no formato `AAAA-MM`, `q` e `cliente`. A lista de parcelas usa `/locacao/api/v1/contas-a-receber/parcelas` com `situacao`, `inicio`, `fim` e `ordem`. As opções de `ordem` são `vencimento`, `pagamento`, `recentes`, `cliente` e `valor`.

### Financeiro de Locação

A versão 22 cria `locacao_fornecedor_oficina`, `locacao_conta_pagar`, `locacao_conta_pagar_parcela`, `locacao_conta_pagar_pagamento`, `locacao_caixa_lancamento` e `locacao_caixa_fechamento`. Use `--mysql-prepare` para criar as tabelas e conceder acesso à conta web. O mesmo fornecedor da filial pode ser usado no lançamento avulso e na conta a pagar. O extrato lê cada baixa na data da movimentação e o estorno na data do estorno. O resultado por competência agrega títulos e avulsos com o vínculo às origens. A previsão agrega o saldo ainda em aberto por vencimento.

As rotas autenticadas ficam em `/locacao/api/v1/caixa`, `/locacao/api/v1/caixa/resultado`, `/locacao/api/v1/contas-a-pagar` e `/locacao/api/v1/fechamentos`. A trava de filial sincroniza pagamentos, recebimentos, estornos, lançamentos e fechamentos mensais. Uma prévia mensal com dados alterados exige nova conferência. Depois da confirmação, a revisão preservada permanece disponível mesmo se a competência for reaberta.

A migração de Locação 26 → 27 cria `locacao_caixa_conta` e adiciona `cash_account_id` opcional a lançamentos avulsos, baixas a receber e pagamentos. Aplique `--migrate` com `TONNI_PRODUCT=locacao` e conceda `SELECT, INSERT, UPDATE` sobre a nova tabela à conta web. O provisionador local aplica essa concessão. Inclua a tabela no backup do segmento. A API de contas usa `/locacao/api/v1/caixa/contas`; a consulta do extrato aceita `conta`, com o UUID vazio para a Conta principal. Os registros anteriores preservam os mesmos valores e continuam visíveis na Conta principal.

### Compras de Locação

A versão 23 acrescenta `locacao_compra_locacao`, `locacao_compra_locacao_item`, `locacao_compra_locacao_recebimento` e `locacao_compra_locacao_acervo`. Use `--mysql-prepare` para criar as tabelas, incluir a chave estrangeira da conta a pagar e conceder acesso à conta web. As chaves compostas preservam o fornecedor, os itens, as unidades incorporadas e a conta na mesma empresa e filial.

A carteira autenticada fica em `/locacao/api/v1/compras`. A confirmação, o encerramento e o recebimento conferem a versão da compra. Cada recebimento pode registrar novas unidades do acervo na mesma transação e aceita reenvio idêntico pelo identificador da operação. Para o vínculo financeiro, a conta a pagar valida o estado final e o valor recebido sob a mesma trava da filial. Alterações de situação e consultas à compra ficam na auditoria.

### Lembretes e documentos de Locação

A versão 24 acrescenta `locacao_lembrete_locacao` e `locacao_documento_locacao` no `tonni_core`. Execute `--mysql-prepare` para criar as tabelas, a chave de vínculo à emissão da ordem e as concessões para web e worker. Os arquivos privados e os vínculos de lembretes integram o backup do banco. A API autenticada fica em `/locacao/api/v1/lembretes`.

A versão 43 cria `locacao_aviso_diario_locacao` e acrescenta `automatic_on` e `automatic_part` a `locacao_lembrete_locacao`. Faça backup de Locação e execute `--migrate` com `TONNI_PRODUCT=locacao`. A web recebe `SELECT, INSERT, UPDATE` na configuração. O worker recebe `SELECT, UPDATE` na configuração e `SELECT, INSERT, UPDATE` nos lembretes. O provisionador local aplica as concessões. Inclua a configuração, as duas colunas e a fila no backup do segmento.

`GET /locacao/api/v1/lembretes/avisos-diarios` retorna a configuração, a próxima conferência e os totais da última execução. O PUT recebe `company`, `branch`, `version`, `enabled`, `rentals`, `payments`, `channel` e `time` no formato `HH:mm` ou `HH:mm:ss` com segundos zerados. Configure o horário de Brasília. O perfil Administrador com Operações altera a regra da própria filial. Avisos de parcelas exigem Financeiro. Canais externos também exigem Clientes e a configuração habitual do canal da filial.

O worker processa `locacao.planejar_avisos_diarios` uma vez por filial e por dia. A primeira ativação após o horário gera uma conferência imediata. Se a fila retomar em outro dia, ela consulta os vencimentos do dia atual. A execução seguinte é agendada com a versão da regra. Alterações após a conferência passam a valer na próxima. Pausar cancela os envios automáticos que ainda aguardam processamento. Desative o módulo depois de pausar a regra e tratar avisos ainda abertos.

Locações entram pela data de fim do contrato confirmado, com saída registrada e saldo de equipamentos por devolver. Pagamentos entram por parcela aberta no dia do vencimento. Cada origem gera um aviso por dia. O canal e o destinatário são conferidos novamente antes do envio externo, assim como a parcela ou a locação. Para e-mail, o endereço vem da ficha do cliente na filial. Para WhatsApp, o sistema usa o único contato válido com WhatsApp preferido ou, na ausência de preferência, o único contato compatível. Ausência de destinatário inequívoco ou de canal disponível leva o aviso ao painel. Avisos de cobrança ficam restritos a contas com Financeiro.

A versão 25 acrescenta `locacao_perfil_acervo_locacao`, com vínculo ao patrimônio da mesma empresa e filial. A conta web recebe `SELECT, INSERT, UPDATE`. A tabela guarda a categoria e a foto privada de até 3 MB com resumo SHA-256. Inclua a tabela no backup de Locação. O download exige Operações na filial, verifica a integridade e registra a consulta. A API autenticada `/locacao/api/v1/acervo` aceita JSON e aceita formulário com os campos `dados` em JSON e `foto` no envio com imagem.

A versão 26 inclui os valores de avaria e limpeza no perfil do acervo e na reserva individual de Locação. A devolução guarda o indicador de limpeza conferido na vistoria. As colunas mantêm o valor padrão zero nos contratos e nas vistorias anteriores. Para atualizar os valores no acervo pela API, informe `fees.damage` e `fees.cleaning` com permissão de administrador e Financeiro. Nas etapas, use `limpeza_necessaria` para a vistoria e `confirmar_indenizacoes` para confirmar o acerto com adicionais. As consultas de contrato, acerto e cobrança seguem as permissões da filial.

O canal **Painel** funciona com a aplicação web. Para habilitar e-mail em uma filial, configure `Tonni:RentalReminders:Branches:<filial sem hífens>:EmailEnabled` e o SMTP em `Tonni:Smtp` na web e no worker. Para WhatsApp, configure o `WhatsAppEndpoint` HTTPS e o `WhatsAppToken` da mesma seção da filial. O adaptador envia um POST JSON com `id`, `phone`, `subject` e `message`, token Bearer e cabeçalho `Idempotency-Key`. O gateway deve usar essa chave para evitar duplicação em retentativas. Os anexos ficam disponíveis por download autenticado no Tonni.

Monitore a fila `locacao.enviar_lembrete` por filial. Alterações no destinatário e o encerramento da cobrança vinculada bloqueiam o envio programado. O teste automatizado valida o agendamento, o reagendamento, a alteração do destinatário e o reenvio duplicado com transporte simulado. SMTP e WhatsApp dependem de configuração e homologação com os provedores do piloto.

### Transferência do ambiente anterior

O [utilitário de transferência](../tools/Tonni.Transfer/Program.cs) copiou os oito segmentos em uma transação MySQL e comparou 1.234 registros em 144 tabelas. O modo `--verify` repetiu a comparação após o commit. O relatório por tabela está em `.tonni-local/mysql-transfer-report.json`. Os backups PostgreSQL com manifesto SHA-256 e a cópia SQL inicial de `tonni_core` estão em `.tonni-local/pg-mysql-20261130`. Os anexos continuam nos buckets dos segmentos. Após a validação, as oito bases de origem e duas bases auxiliares de teste do Tonni foram excluídas do PostgreSQL, e o contêiner antigo foi desligado.

## Backup, restauração e reversão

O pacote de um segmento reúne suas tabelas do `tonni_core`, os arquivos do bucket privado e as chaves de proteção da aplicação. O manifesto `segmento.json` identifica a versão do esquema e da imagem, as contagens, a próxima numeração de cada tabela com sequência automática e os hashes SHA-256. O arquivo `estrutura.sql` guarda a definição das tabelas da origem. A ferramenta grava o manifesto depois de copiar o conteúdo.

| Variável | Valor |
|---|---|
| `TONNI_PRODUCT` | Pasta do produto, por exemplo, `seguranca`. |
| `TONNI_ARCHIVE_DATABASE` | Conexão ao `tonni_core` de origem ou de destino. A conta de operação lê a versão, as tabelas e o metadado do segmento. O ensaio precisa criar tabelas temporárias. A restauração precisa alterar a sequência e inserir nas tabelas desse segmento. |
| `TONNI_ARCHIVE_DIRECTORY` | Diretório privado do pacote. Use uma pasta vazia para exportar. |
| `TONNI_ARCHIVE_IMAGE` | Referência exata da imagem ou publicação em uso. É obrigatória na exportação. |
| `TONNI_ARCHIVE_S3_ENDPOINT`, `TONNI_ARCHIVE_S3_BUCKET`, `TONNI_ARCHIVE_S3_KEY`, `TONNI_ARCHIVE_S3_SECRET` | Conexão ao armazenamento do ambiente. Use o bucket `tonni-{segmento}` da própria implantação. |
| `TONNI_KEY_DIRECTORY` | Diretório de chaves do produto na origem ou diretório vazio no destino. |

1. Suspenda a web e o worker do produto durante a exportação. Assim, as tabelas, arquivos e chaves representam o mesmo ponto. Armazene o pacote como dado sensível e limite o acesso ao usuário de operação. Configure permissões restritivas no diretório pai antes de exportar.

   ```sh
   dotnet /app/worker/Tonni.Worker.dll --segment-backup
   ```

2. Exercite o pacote em uma instalação de teste autorizada com a mesma versão do esquema. O ensaio verifica os hashes, restaura em tabelas temporárias e compara conteúdo, sequências e chaves estrangeiras. As tabelas de trabalho são descartadas ao fechar a conexão.

   ```sh
   dotnet /app/worker/Tonni.Worker.dll --segment-rehearse
   ```

3. Para recuperar o produto, prepare as tabelas vazias da versão registrada usando `--migrate` com a publicação correspondente. Use o `tonni_core` do destino, o bucket privado vazio e o diretório de chaves vazio. Mantenha a implantação de destino parada. A restauração valida o produto, o esquema e os arquivos antes de inserir. A transação do banco é confirmada depois da cópia e conferência dos objetos e das chaves. Se a operação falhar durante a cópia, prepare um bucket e um diretório vazios para a próxima tentativa.

   ```sh
   dotnet /app/worker/Tonni.Worker.dll --segment-restore
   ```

4. Configure os segredos dos conectores no destino e disponibilize as chaves para a web e o worker. Se a origem é Windows, faça o ensaio de identidade com um perfil capaz de descriptografar as chaves DPAPI. Teste login, leitura de um anexo privado, PDF emitido e, em SST, acesso autorizado a um registro clínico protegido. Confira o estado da fila antes de voltar a processar tarefas e direcione o tráfego apenas do segmento recuperado.
5. Para reverter uma falha da aplicação, reative a imagem anterior do segmento quando o esquema for compatível. Em caso de incompatibilidade, recupere o pacote correspondente à versão anterior em um destino isolado. Registre as transações posteriores ao backup que precisam de reconciliação.

Se as definições da instalação recém-migrada divergirem das que estavam na origem, use o `estrutura.sql` de um pacote confiável. Confira o SHA-256 em `StructureSha256` e aplique o arquivo pelo cliente MySQL em um destino isolado que ainda esteja sem as tabelas e a linha de versão desse produto. O arquivo cria a estrutura vazia e registra a versão do próprio segmento. Depois execute a restauração e o roteiro de conferência.

Para repetir o ensaio automatizado, configure `TONNI_ARCHIVE_DATABASE` com o MySQL local provisionado com dados fictícios. Passe o caminho do worker compilado. O teste usa armazenamento simulado e arquivos temporários.

```powershell
node tests/segment-recovery.mjs src/Tonni.Worker/bin/Debug/net10.0/Tonni.Worker.dll
```

Para uma cópia integral da instalação, ainda é possível usar `mysqldump --single-transaction --no-tablespaces --set-gtid-purged=OFF --result-file=tonni_core.sql tonni_core` com as escritas suspensas. Os comandos `--objects-export` e `--objects-import` continuam disponíveis para operações apenas no bucket.

Ordens abertas com etapas adicionais precisam de uma versão do aplicativo que interprete essas etapas durante a reversão. Para voltar a uma versão anterior a esse recurso, use o ponto de restauração anterior à criação dessas ordens e reconcilie as operações registradas depois dele.

Depois de emitir cobranças periódicas em Água e Gás, use uma versão que reconheça o vínculo com o contrato e sua competência. Para reverter a uma versão anterior ao esquema 23, restaure um ponto anterior à primeira cobrança periódica e reconcilie os títulos e baixas posteriores.

## Atualização da carteira de acidentes de SST

A migração SST 78 → 79 acrescenta o tipo e a última alteração à ocorrência e o vínculo opcional com a ocorrência ao atestado. A chave estrangeira confere empresa, filial, estabelecimento e trabalhador. A migração recupera a última gravação das ocorrências a partir da auditoria e mantém vazios os tipos sem classificação anterior. Execute `--migrate` com `TONNI_PRODUCT=sst` antes de atualizar a web e o worker. O provisionador local aplica as novas concessões de leitura por coluna em `sst_atestado` e `sst_atendimento_clinico`.

Inclua os acidentes, os atestados, os eventos do eSocial e as chaves do segmento no backup protegido. Para o S-2230, configure o arquivo `evtAfastTemp.xsd` e suas dependências no diretório de esquemas de eventos. O fluxo reaproveita o certificado A1 conferido do empregador e o XSD de lotes. A transmissão externa deve ser homologada separadamente. [Documentação técnica do eSocial](https://www.gov.br/esocial/pt-br/documentacao-tecnica/documentacao-tecnica)

A migração SST 79 → 80 acrescenta o vínculo com o início aceito e a data final à comunicação de término. A chave estrangeira usa empresa e filial. O índice mantém um início e um término por origem e ambiente. Faça backup do segmento e aplique a migração com `TONNI_PRODUCT=sst` e `--migrate` antes de atualizar a web e o worker. Os eventos anteriores continuam vinculados aos mesmos registros de origem. Atualize a imagem de recuperação de SST para a mesma versão do esquema usada no backup.

## Painel por empregador em SST

`GET /sst/api/v1/painel-empregador` combina `grupo`, `empregador`, `pai`, `periodo`, `de`, `ate` e `p`. Operações e Relatórios liberam o painel da filial em uso. A propriedade `health` exige também autorização clínica. Os filtros de empresa e estabelecimento identificam cadastros da filial e nunca selecionam outro contexto. O painel registra `sst.painel_empregador` na auditoria e responde com `Cache-Control: no-store`.

Os totais operacionais usam vínculos e estabelecimentos ativos e ocorrências visíveis. O recorte clínico reaproveita os atestados confirmados e a apuração de jornadas. O grupo filtra tanto os atestados quanto as jornadas previstas. A data usada para a CAT é a do registro local do primeiro retorno aceito com recibo em produção por evento. Uma retificação mantém o aceite original no histórico. A lista de CATs tem 25 eventos por página. A consulta usa o esquema atual do MySQL.

## Taxas de acidentes e horas de exposição em SST

A migração MySQL 96 → 97 cria `sst_horas_exposicao_revisao`. Faça o backup de SST, execute `--migrate` com `TONNI_PRODUCT=sst` e conceda `SELECT, INSERT` nessa tabela à conta web. O provisionador local aplica a mesma concessão. A chave composta impede vincular uma apuração a estabelecimento de outra empresa ou filial. O backup do segmento inclui a tabela e as revisões.

O painel devolve `accidentRates` sob os mesmos filtros de empregador, grupo, estabelecimento e datas. A base usa apurações inteiras consecutivas do recorte para os estabelecimentos ativos e os que tiveram registros ou ocorrências. Escopos parciais, horas nulas ou incompatíveis e acidentes sem classificação ficam pendentes. A frequência usa ocorrências típicas e doenças ocupacionais pela data do acidente, com trajeto contado à parte. A gravidade usa os totais informados de dias perdidos e debitados. As duas taxas são por milhão de horas e usam, respectivamente, duas casas e arredondamento inteiro. [ANEEL, indicadores de segurança](https://www.gov.br/aneel/pt-br/assuntos/seguranca/seguranca-do-trabalho-e-das-instalacoes)

`POST /sst/api/v1/horas-exposicao` cadastra. O GET de `/{id}` retorna a apuração e suas revisões. O PUT de `/{id}` registra correção, arquivamento ou restauração. Nas gravações envie `operation`, `company`, `branch`, `establishment`, `from`, `through`, `hours` como texto decimal, e `reference`. A edição exige a `version` da ficha e preserva o período e o estabelecimento. Uma operação repetida devolve a revisão original. Períodos ativos do mesmo estabelecimento não se sobrepõem. Os totais de dias e a gravidade exigem autorização clínica. Envie `lostDays` e `debitedDays` juntos. Sem ambos, a gravidade fica pendente. Operações e Relatórios liberam consulta na filial. A gravação exige também o perfil Administrador.

## Registro de FAP em SST

A revisão MySQL 95 de SST cria `sst_fap_revisao`. A chave composta prende cada revisão ao estabelecimento da mesma empresa e filial. As operações são únicas por filial e as revisões são únicas por estabelecimento e vigência. A conta web precisa de `SELECT, INSERT` nessa tabela. Execute `--migrate` para SST e aplique essas concessões antes de publicar a web atualizada. `--mysql-prepare` também concede o acesso local.

O GET de `/sst/api/v1/fap` aceita `pai`, `ano`, `arquivados` e `p`. O GET de `/{site}/{year}` abre a ficha com a trilha completa. O POST da coleção cadastra. O PUT do detalhe exige o mesmo estabelecimento, ano e revisão lidos no formulário. O POST em `/{site}/{year}/situacao` registra o arquivamento ou a restauração em nova revisão. As gravações exigem `operation`, `company` e `branch`, conferem a sessão e a autorização vigente e rejeitam a sobreposição de versões. Envie `factor` como texto com vírgula ou ponto e até quatro casas decimais. A gravação trata bloqueio e efeito suspensivo como indicações copiadas do extrato. [FAP, Ministério da Previdência Social](https://www.gov.br/previdencia/pt-br/assuntos/previdencia-social/saude-e-seguranca-do-trabalhador/fap)

O painel por empregador consulta as últimas revisões ativas dos anos incluídos no período para o estabelecimento selecionado. A consulta de FAP exige Operações, Relatórios e Financeiro. As gravações exigem também perfil Administrador na filial. O cadastro guarda o valor de consulta do FAPWeb informado pela equipe.

## Benefícios do INSS em SST

A migração 95 → 96 cria `sst_beneficio_inss` e `sst_beneficio_inss_revisao`. Execute `--migrate` com `TONNI_PRODUCT=sst` e conceda `SELECT` e `INSERT` nas duas tabelas à conta web. O provisionador local aplica essas concessões. O backup do esquema 96 inclui as tabelas e precisa das chaves de proteção de dados do produto para recuperar os números dos benefícios.

`/sst/api/v1/beneficios-inss` consulta e cadastra benefícios. O detalhe em `/{id}` exibe revisões com número mascarado. O GET de `/{id}/edicao` recupera os campos do formulário com `Cache-Control: no-store`. O PUT do detalhe registra a correção e o POST em `/{id}/situacao` arquiva ou restaura por nova revisão. Nas gravações, envie `operation`, `company` e `branch`. Envie também `version` para alterações. A consulta aceita `grupo`, `empregador`, `pai`, `trabalhador`, `especie`, `de`, `ate`, `arquivados`, `q` e `p`. As datas são inclusivas e um benefício sem término informado segue vigente para o recorte.

## Jornadas e taxa de absenteísmo em SST

A migração 80 → 81 cria `sst_jornada_trabalho` no MySQL. Execute `--migrate` com `TONNI_PRODUCT=sst` e conceda `SELECT`, `INSERT` e `UPDATE` nessa tabela à conta web de SST. O provisionador local aplica a concessão. O vínculo do trabalhador e do estabelecimento é validado dentro da empresa e da filial. A cópia de SST inclui a tabela e a recuperação exige a mesma versão do esquema do backup.

As rotas `/sst/api/v1/atestados/jornadas` e `/sst/atestados/jornadas` administram vigências de até 366 dias. Cadastre os dias regulares e as exceções de expediente. A web serializa as gravações na filial para evitar vigências simultâneas sobrepostas. `/sst/api/v1/atestados/painel` devolve dias previstos e perdidos, dias de afastamento sem jornada, trabalhadores com dias previstos e a taxa quando disponível. Os acessos ao painel e as alterações nas jornadas ficam na auditoria.

A migração SST 81 → 82 acrescenta a coluna opcional `occupational_snapshot` aos atestados. A web registra a função e os GHEs de novos atestados no momento do cadastro. Os atestados existentes conservam seus campos e entram nos novos agrupamentos com o contexto ocupacional disponível no registro. A API do painel devolve `breakdowns` com estabelecimento, função, GHE e CID principal. Inclua `sst_atestado` no backup e use uma imagem de recuperação da versão correspondente.

## Portal de solicitações de treinamento em SST

A migração SST 82 → 83 cria `sst_treinamento_solicitacao_codigo` e preserva a carteira de treinamento. Execute `--migrate` com `TONNI_PRODUCT=sst` e conceda à conta web apenas `SELECT, INSERT, UPDATE` nessa tabela, conforme o provisionador local. Inclua a tabela e as chaves de proteção do segmento no backup. A emissão guarda o hash do código. A abertura anônima usa formulário com proteção contra falsificação de requisições, limite de tentativas por endereço e sessão de formulário válida por 20 minutos.

## Painel financeiro de Dedetização

Abra **Painel financeiro** pelo menu ou pelas carteiras de contas a receber e a pagar. Selecione o mês e o regime para consultar o resultado e a série de 13 meses. O **Caixa** lança cada baixa ou estorno na data registrada. A **Competência** considera a competência do contrato, a data do atendimento para cobranças vinculadas sem competência, ou a emissão para registros avulsos e despesas. Títulos e despesas cancelados ficam fora do total por competência.

O valor médio de caixa considera as baixas positivas do mês. Por competência, considera os títulos ativos do mês. O saldo previsto reúne as parcelas em aberto com vencimento a partir de hoje, dentro de 30 dias. Os saldos totais, as faixas de atraso, os clientes devedores e os contratos em risco usam a posição atual. A previsão usa somente parcelas e representa a diferença esperada entre entradas e saídas nesse intervalo. O valor emitido por contrato recorrente segue a competência selecionada.

A consulta exige **Relatórios** e **Financeiro** e registra auditoria. O técnico com as duas permissões consulta as origens ligadas às próprias ordens atribuídas. O administrador consulta a filial selecionada. A API está em `GET /dedetizacao/api/v1/financeiro/painel`, com `mes=AAAA-MM` e `regime=caixa` ou `regime=competencia`. O painel usa os títulos, parcelas, baixas, estornos e vínculos de contrato existentes.

## Fornecedores e categorias de despesas em Dedetização

A revisão 37 cria `dedetizacao_manejo_fornecedor` e `dedetizacao_manejo_categoria_financeira`, com leitura, inclusão e alteração pela conta web. Em `dedetizacao_manejo_despesa`, inclui `supplier_id`, `category_id` e `category_name` opcionais. As chaves compostas validam os vínculos na mesma empresa e filial. Aplique `TONNI_PRODUCT=dedetizacao` com `--migrate` e as concessões antes de atualizar a aplicação. O provisionador local concede essas permissões. Inclua as tabelas e a revisão do segmento no backup.

As coleções `/dedetizacao/api/v1/financeiro/fornecedores` e `/dedetizacao/api/v1/financeiro/categorias` aceitam busca, paginação e situação. Use um `operation` UUID no cadastro e `version` para editar ou mudar a situação. No JSON da despesa, `supplierId` e `categoryId` registram os vínculos. Omitir o campo em uma edição conserva o vínculo, e o UUID vazio remove a associação. O favorecido digitado permanece disponível. O filtro da lista usa `fornecedor` e `categoria`. Informe um UUID vazio para consultar lançamentos sem aquele vínculo.

## Encerramento de recorrências de Dedetização

Abra **Contratos recorrentes** pelo menu ou pelo detalhe da ordem. A lista permite buscar pelo número da ordem, contrato ou cliente e consultar os contratos ativos ou encerrados. O administrador com **Operações** pode encerrar a recorrência. O técnico com a mesma permissão consulta as ordens atribuídas.

Informe o último dia de vigência e o motivo. Confira as visitas afetadas e confirme. O sistema cancela as visitas recorrentes em aberto posteriores ao último dia, registra a decisão na auditoria e mantém o histórico. Retire antes as visitas de roteiros programados. Se houver atendimento realizado ou cobrança recorrente por serviço posterior à data informada, confira o histórico e a data antes de tentar novamente. Se a agenda ou a ordem mudar depois da conferência, a tela pede nova conferência.

As visitas realizadas até o último dia continuam elegíveis para cobrança. As parcelas e baixas existentes continuam disponíveis. Retornos técnicos avulsos seguem o fluxo de visitas. O encerramento fica no detalhe com data, motivo, autor, horário e total de visitas canceladas.

No **Painel financeiro**, a perda de recorrência é a porcentagem dos contratos ativos no início do mês que encerraram a vigência no período. O fim do mês ou o dia atual delimita a apuração. Contratos iniciados e encerrados no mesmo mês aparecem na lista de encerramentos. A lista exibe até dez contratos e o último recebimento ainda ativo até a data de corte. A taxa fica em branco quando a base inicial é zero. A referência do concorrente mostrou a seção de perda de recorrência. A fórmula usada é a definida para o Tonni.

A API está em `/dedetizacao/api/v1/contratos-recorrentes`. Consulte a lista e o detalhe com `GET`. Use `POST /{id}/previa` e `POST /{id}/encerramento` sob o mesmo prefixo. A revisão 35 cria `dedetizacao_manejo_recorrencia_encerramento` com chave da ordem e da filial e acesso de leitura e inserção para a conta web. Inclua a tabela no backup do segmento. Use `--mysql-prepare` na implantação.

## Saúde financeira e posições de caixa de Dedetização

No **Painel financeiro**, os prazos médios contam dias corridos da emissão ao recebimento ou pagamento. Cada baixa ativa pesa pelo valor que movimentou. O painel considera os estornos registrados até a data de corte do mês selecionado. O recebimento acumulado agrupa o valor líquido pelo cliente da filial. A lista mostra até dez clientes e a média inclui todos os clientes com saldo líquido positivo.

Abra **Posições de caixa** e informe o saldo efetivamente conferido no fim do dia e a origem da conferência. Um administrador com Financeiro pode cadastrar, editar, arquivar e restaurar pelo formulário e pela lista. Uma data identifica uma posição por filial. A posição ativa mais recente até a data de corte serve de referência. O saldo estimado acrescenta os recebimentos e desconta os pagamentos posteriores àquela data até o corte.

O consumo líquido do mês é a parcela positiva de pagamentos líquidos menos recebimentos líquidos. A autonomia divide o saldo estimado disponível pelo consumo quando existe consumo positivo. Se houver saldo conferido e o mês estiver sem consumo líquido, o painel mostra essa condição. O saldo e a pontuação da filial aparecem para administradores com acesso financeiro. Os demais indicadores de um técnico autorizado seguem suas ordens atribuídas.

A pontuação do Tonni usa o caixa do mês atual e exige uma posição de caixa cadastrada. A margem vale até 30 pontos, com um ponto por ponto percentual positivo. A inadimplência vale até 25 pontos, proporcionais à parte do saldo a receber que está em dia. A autonomia vale até 25 pontos, proporcionais a até seis meses de caixa. Com saldo positivo e sem consumo, recebe 25 pontos. O crescimento dos recebimentos líquidos começa em dez pontos, ajustado em meio ponto por ponto percentual de variação mensal, de zero a vinte pontos. Quando o mês anterior tem receita líquida igual ou inferior a zero, o crescimento fica na base de dez pontos.

A API de administração está em `/dedetizacao/api/v1/financeiro/posicoes-de-caixa`. A revisão 34 cria `dedetizacao_manejo_posicao_caixa` com vínculo à filial. Use `--mysql-prepare` na implantação.

## Análises financeiras de Dedetização

Abra **Análises financeiras** pelo menu ou pelo Painel financeiro. A tela oferece filtros de mês, serviço, região, frequência, tipo de local e pagamento. A região e o tipo de local vêm da revisão de endereço da visita vinculada ou do local registrado no atendimento. A receita e a despesa mensal usam baixas e estornos na data do movimento. As médias usam as baixas positivas ainda ativas até o fim do mês selecionado.

O campo **Custo previsto interno** está no formulário de orçamento e pode ser ajustado enquanto o orçamento estiver em rascunho. O relatório usa o valor aprovado na primeira baixa positiva daquela ordem. As cobranças recorrentes da mesma ordem mantêm o vínculo com esse custo. Orçamentos antigos com custo em branco aparecem na coluna **Orçamentos sem custo** quando o primeiro recebimento cai no recorte. Nesses serviços, a coluna de custo soma os valores conhecidos. O resultado estimado e a margem ficam em branco. A proposta em PDF apresenta o preço de venda e os termos comerciais.

A evolução mostra 12 meses de receita e despesa e a receita do mesmo período no ano anterior. A sazonalidade organiza as receitas líquidas pelos meses dos três anos exibidos. A safra trimestral usa o primeiro pagamento ativo do cliente segundo os filtros e considera o histórico anterior ao gráfico. Cada coluna mostra a proporção da safra com pagamento ativo naquele trimestre. Na inadimplência por serviço, o saldo é atual e reúne as parcelas vencidas no mês selecionado, classificadas pela forma de pagamento prevista no título.

O CSV usa as mesmas regras e o mesmo recorte da tela. Tanto a página quanto a API exigem **Relatórios** e **Financeiro**. Para técnicos com essas permissões, a consulta usa as ordens atribuídas na filial atual. A API é `GET /dedetizacao/api/v1/financeiro/analises` e aceita `mes`, `servico`, `regiao`, `frequencia`, `tipoLocal`, `pagamento` e `formato=csv`. A revisão 33 adiciona a coluna opcional `estimated_cost` em `dedetizacao_manejo_orcamento`. Use `--mysql-prepare` na implantação.

## Captação por formulário em Dedetização

Faça a cópia de Dedetização e aplique a migração MySQL 29 → 30 com `TONNI_PRODUCT=dedetizacao` e `--migrate`. A versão cria `dedetizacao_captacao_formulario` e `dedetizacao_captacao_solicitacao`. Conceda `SELECT, INSERT, UPDATE` nessas tabelas à conta web do segmento. O provisionador local aplica essas permissões. Inclua as duas tabelas e o chaveiro da web no backup. A aplicação protege o código de cada link no banco e usa o hash para localizar o formulário ativo.

Configure `Tonni__PublicOrigin` com a origem HTTPS e preserve o prefixo do produto. A página `/dedetizacao/solicitar-orcamento/{chave}` usa limite de requisições por IP, proteção contra falsificação de formulário e resposta sem cache. Preserve esses cabeçalhos e use logs agregados para as rotas públicas que incluem o código de acesso. Se o chaveiro se perder, o administrador pode renovar o link.

A API administrativa usa `/dedetizacao/api/v1/captacao/formularios` e `/dedetizacao/api/v1/captacao/solicitacoes`. Operações de gravação usam a proteção da sessão e a revisão da ficha. O formulário público usa `GET` e `POST` em `/dedetizacao/api/v1/solicitar-orcamento/{chave}`. Um reenvio idêntico do identificador de operação devolve o protocolo original. O aceite concorrente preserva uma oportunidade por solicitação. Triagem, mudança de link e registro de entrada ficam na auditoria da filial.

## Recebimento por WhatsApp em Dedetização

A migração 30 → 31 adapta `dedetizacao_captacao_solicitacao` para receber as duas origens no mesmo protocolo da filial. Inclua a tabela no backup do produto. As permissões já usadas pela conta web para a captação continuam válidas.

Configure `Tonni__WhatsAppCaptacao__SegredoAplicativo` com o segredo do aplicativo Meta e `Tonni__WhatsAppCaptacao__TokenVerificacao` com o token usado para verificar o endereço de recebimento. Use o gerenciador de segredos do ambiente. Para cada telefone autorizado, configure `Tonni__WhatsAppCaptacao__Canais__<id-do-telefone>__ContaWhatsApp`, `__Empresa`, `__Filial` e, para apresentar o link ao administrador, `__NumeroPublico`. A conta precisa corresponder ao identificador enviado em `entry.id`, e o identificador do telefone a `metadata.phone_number_id`. Empresa e filial são UUIDs do Tonni. O número público usa código do país e DDD, somente com dígitos.

Cadastre o endereço HTTPS `/dedetizacao/api/v1/captacao/whatsapp` no aplicativo Meta e habilite o campo `messages` da conta piloto. Preserve o corpo bruto e o cabeçalho da assinatura no proxy. Permita até 3 MB de corpo na rota e omita a consulta da verificação e o conteúdo das mensagens dos logs de acesso. O recebimento exige correspondência de conta e número, valida o HMAC-SHA256 e descarta reenvios já registrados. Use uma conta e número de teste para conferir a entrega real e a filial na fila. [Configuração do endereço de recebimento na Meta](https://developers.facebook.com/documentation/business-messaging/whatsapp/webhooks/create-webhook-endpoint) · [Formato e limites das notificações](https://developers.facebook.com/documentation/business-messaging/whatsapp/webhooks/overview)

## Manutenções realizadas em Climatização

A migração 40 acrescenta `sheet` em `climatizacao_evidencia_visita_clima` no `tonni_core`. Os registros anteriores recebem o valor falso. O download do PDF ou da imagem passa pela mesma autorização e auditoria dos arquivos de visita. A verificação de conteúdo é a mesma usada para os demais anexos do produto.

A listagem em `/climatizacao/visitas` mantém a última solicitação da etapa de execução, o último agendamento relevante e o registro da visita ou do trabalho na ordem. Um reagendamento ativo substitui o cancelado na listagem da ordem. A origem registra execução pela ordem, visita informada, equipe externa, folha preenchida, solicitação por QR ou agenda. A API autenticada usa `/climatizacao/api/v1/visitas/manutencoes`.

Configure a decisão da etapa **Execução da manutenção** em **Regras de aprovação**. Uma ordem com pedido aberto aparece em **Aguardando aprovação**. O responsável autorizado abre o pedido na ordem para aprovar ou devolver. A devolução registra a justificativa e permite nova solicitação. O relatório **Conformidade do PMOC** e seus arquivos CSV e PDF usam o nome do responsável pela aprovação do evento aplicado. Uma execução confirmada sem regra de aprovação tem situação própria na listagem.

## Relatórios gerenciais de Climatização

Em **Relatórios**, escolha uma consulta de orçamentos, ordens, clientes ou equipamentos. Use o período para resumir os orçamentos, listar os serviços realizados ou ver o ranking de clientes. Use as janelas de 7, 15 ou 30 dias para orçamentos em aberto e carteira de ordens. A consulta de clientes sem atendimento usa janelas de 90, 180 ou 365 dias. O inventário filtra pelo tipo, refrigerante, capacidade em BTU/h e situação.

Abra **Como calculamos** para conferir a origem e o critério dos indicadores. A taxa de aprovação divide os aprovados e convertidos pelo total de aprovados, convertidos e recusados. O valor dos serviços realizados vem das ordens concluídas e segue a permissão Financeiro. As consultas operacionais respeitam a filial e as ordens atribuídas ao técnico. A consulta de clientes sem atendimento exige acesso administrativo aos clientes e ordens porque considera todas as conclusões da filial.

Os botões **Exportar CSV** e **Exportar PDF** usam os filtros informados. A coluna **Ficha** abre o registro de origem. A API oferece as mesmas consultas em `/climatizacao/api/v1/relatorios/gestao/{tipo}`. A central mantém o acesso a **Conformidade do PMOC** e aos relatórios consolidados existentes.

## Serviço já realizado em Climatização

Em **Ordens de Serviço → Nova ordem**, escolha **O serviço já foi realizado**. Para atendimento avulso, preencha a própria ordem. **Registrar manutenção realizada** permite escolher o cliente e o local uma vez e registrar a atividade, a temperatura e as observações de cada equipamento. O limite é de 25 equipamentos por envio. Confirme pelo formulário para criar as ordens. O resultado abre cada visita registrada. **Registrar conserto feito** abre o formulário com causa, trabalho executado, peças e evidências. Os atalhos já levam o local e o equipamento selecionados na ordem. Conserto, foto, áudio e folha também reaproveitam o cliente selecionado. Ao mudar o cliente ou o local no formulário, confira as novas opções de equipamento.

Os botões **Preencher com foto ou áudio** e **Preencher com a folha** abrem o formulário de visita com preparação de sugestões. O reconhecimento roda no servidor de Climatização. Revise o texto e cada campo antes de aplicar e salvar. A opção da folha preserva o arquivo original como anexo privado. A leitura também aceita texto colado. Configure o ambiente Python e, para áudio, a pasta completa do modelo, com configuração, pesos, tokenizador e vocabulário. [Configuração da leitura de materiais](#leitura-local-de-materiais-em-climatizacao)

A conclusão automática usa a data real do serviço e depende das etapas, evidências e aprovações vigentes. A API de registro conjunto usa `POST /climatizacao/api/v1/visitas/preventivas` e `GET /climatizacao/api/v1/visitas/preventivas/{id}`. O envio inclui um identificador de operação e retorna o mesmo conjunto quando repetido com os mesmos dados. A versão 88 do esquema acrescenta as tabelas de registro preventivo e seus vínculos de ordem. O provisionador local concede leitura e inserção à conta web.

## Registro de conserto feito em Climatização

A versão 41 acrescenta `repair_json` à tabela `climatizacao_registro_visita_clima` no `tonni_core`. A ficha guarda causa e dados das peças. O vínculo ao local e ao equipamento é validado na filial. O envio aceita até 20 peças. Use a descrição da peça e sua unidade ou informe um código ativo de estoque compatível com o cliente e com o modelo. Peças avulsas ficam como evidência de consumo. Peças vinculadas geram um movimento de baixa associado à execução.

A ação **Registrar conserto feito** abre `/climatizacao/visitas/nova?conserto=true`. Sendo elegível ao fechamento direto, a ordem é lançada e concluída na data do conserto. Sem horário informado, o registro usa meio-dia e a ficha indica a ausência de horário. A auditoria mantém o horário real do lançamento. Quando há etapas, campos ou aprovações configuradas, a ordem segue o fluxo da empresa. O saldo é revalidado no momento da baixa. Repetir o mesmo envio recupera a ordem criada.

O relatório de manutenção do conserto histórico usa as etapas registradas de execução e relatório. Causa e peças aparecem no PDF emitido. Uma avaliação de cliente habilitada respeita as 24 horas a partir do lançamento quando a data do conserto é anterior.

## Nota do cliente em Climatização

A migração 39 cria `climatizacao_avaliacao_clima_config`, `climatizacao_avaliacao_clima` e `climatizacao_avaliacao_clima_limite` no `tonni_core`. O provisionamento local aplica as permissões específicas às contas web e worker do segmento. Em outros ambientes, aplique a migração e as concessões equivalentes antes da atualização da aplicação. Inclua as três tabelas e as chaves do produto no backup.

A conclusão da ordem grava o convite e os trabalhos de envio na mesma transação. A fila aguarda 24 horas e valida a filial, a configuração e o contato antes de entregar. A primeira entrega bem-sucedida inicia uma janela de sete dias por cliente na empresa, inclusive entre filiais. Cada canal tem trabalho e situação próprios. A segunda entrega do mesmo convite usa o mesmo link. Retentativas mantêm o identificador da mensagem. O retorno aparece em `/climatizacao/nota-do-cliente`.

A aplicação e o worker usam as mesmas chaves de proteção do produto. Configure `Tonni:PublicOrigin` no worker e o e-mail transacional `Tonni:Smtp` nos dois serviços. Em desenvolvimento, `Tonni:Smtp:PickupDirectory` aceita entrega em pasta. Para WhatsApp, configure `Tonni:ClimateFeedback:Branches:<id da filial em formato N>:WhatsAppEndpoint` e `WhatsAppToken` nos dois serviços. O adaptador usa o transporte WhatsApp já existente. A habilitação fica desligada inicialmente. A API autenticada usa `/climatizacao/api/v1/nota-do-cliente` e `/climatizacao/api/v1/nota-do-cliente/configuracao`. Homologação com os provedores externos pendente.

## Tabelas de saturação em Climatização

A versão 38 do MySQL acrescenta as unidades padrão à tabela `climatizacao_preferencia_usuario`. Execute `--migrate` com `TONNI_PRODUCT=climatizacao`. A mesma conta web já autorizada continua a gravar a própria preferência. Os valores padrão de preferências antigas são bar e Celsius. A configuração usa a revisão da ficha do usuário.

A aplicação incorpora `src/Tonni.Application/Data/ClimateSaturation.csv` na compilação. A tabela contém 1.516 pontos em passos de 1 °C com pressões absolutas em pascal nas curvas de bolha e orvalho. O cálculo interpola o logaritmo da pressão no intervalo de cada fluido. O R-744 tem pontos de −54 °C a 30 °C. A correção de pressão usa a atmosfera padrão ao nível do mar e a estimativa troposférica para a altitude informada. [Interface termodinâmica do CoolProp](https://coolprop.org/coolprop/HighLevelAPI.html) · [Misturas do CoolProp](https://coolprop.org/fluid_properties/Mixtures.html) · [Fatores de pressão do NIST](https://www.nist.gov/pml/special-publication-811/nist-guide-si-appendix-b-conversion-factors/nist-guide-si-appendix-b9) · [Modelo de atmosfera da NASA](https://www1.grc.nasa.gov/beginners-guide-to-aeronautics/earth-atmosphere-equation-metric/)

O gerador `tools/generate-climate-saturation.py` usa CoolProp 8.1.0 e recebe o caminho do arquivo de saída. Gere a tabela na pasta intermediária da tarefa, confira os limites e o erro nos pontos médios e incorpore o CSV validado. A API usa `/climatizacao/api/v1/calculadoras/saturacao`, `/refrigeracao` e `/unidades`, com a permissão de Operações.

## Dimensionamento preliminar em Climatização

O cálculo de ar-condicionado aplica 600 BTU/h por m² sem sol direto ou 800 BTU/h por m² com sol direto, acrescenta 600 BTU/h por ocupante além do primeiro e converte em BTU/h a potência térmica informada para as fontes internas. O cálculo aceita pé-direito de até 3 m. O Tonni procura a primeira classe de referência e os modelos ativos da filial que cobrem a carga integral. A seleção final considera a capacidade nas condições do projeto. [Referência pública de BTU](https://friolab.com.br/ferramentas/calculo-btu-ar-condicionado) · [Conversão de unidades do NIST](https://www.nist.gov/pml/special-publication-811/nist-guide-si-appendix-b-conversion-factors/nist-guide-si-appendix-b8)

A câmara é retangular e usa o mesmo isolamento nas seis faces. A transmitância é a condutividade dividida pela espessura. É possível informar a temperatura do lado externo do piso separadamente. A infiltração usa a diferença de entalpia do ar úmido a 101,325 kPa. As trocas de ar são interpoladas entre 200 e 40.000 pés cúbicos pelos pontos publicados e pelo uso da porta. Fora da faixa ou quando houver medição, informe as trocas por 24 horas. A umidade padrão é 60% externa e 90% interna ou 100% sobre gelo em temperaturas internas negativas. [Manual de dimensionamento da Heatcraft](https://assets.heatcraftrpd.com/literature/miscellaneous/EM.pdf) · [ASHRAE, psicrometria](https://handbook.ashrae.org/Handbooks/F21/SI/F21_Ch01/F21_Ch01_si.aspx) · [ASHRAE, cargas de refrigeração](https://handbook.ashrae.org/handbooks/R18/SI/R18_Ch24/r18_ch24_si.aspx)

As cargas diárias de transmissão, infiltração, respiração e fontes internas são divididas pelas horas de compressor. O produto usa o prazo informado ou o padrão de 24 horas para resfriamento e 12 horas quando cruza o ponto de congelamento. As propriedades de cada perfil podem ser ajustadas. O calor latente entra apenas nessa mudança de fase. A margem padrão é 10%. [Método de câmara fria](https://friolab.com.br/guias/dimensionamento-camara-fria) · [Propriedades térmicas dos alimentos](https://handbook.ashrae.org/handbooks/R18/SI/r18_ch19/r18_ch19_si.aspx)

A respiração usa a massa estocada e interpola o limite superior publicado de cada referência. Para maçã e alface de cabeça, as referências usam os respectivos grupos da tabela 9 da ASHRAE. Para mamão, banana, tomate e batata precoce, o Tonni converte a produção de CO₂ documentada pela UC Davis em mW/kg. A taxa manual tem prioridade e é necessária fora do intervalo de temperatura do produto. Essas curvas estimam carga térmica. A temperatura de conservação depende do produto, da variedade e do estágio de maturação. [Tabela 9 da ASHRAE](https://handbook.ashrae.org/handbooks/R18/SI/r18_ch19/r18_ch19_si.aspx) · [Mamão](https://postharvest.ucdavis.edu/produce-facts-sheets/papaya) · [Banana](https://postharvest.ucdavis.edu/ar/produce-facts-sheets/banana) · [Tomate](https://postharvest.ucdavis.edu/produce-facts-sheets/tomato) · [Batata precoce](https://postharvest.ucdavis.edu/ar/produce-facts-sheets/potato-early-crop)

Os formulários e as rotas JSON `/climatizacao/api/v1/calculadoras/btu` e `/climatizacao/api/v1/calculadoras/camara-fria` exigem Operações na filial. Os dados informados e o resultado são transitórios. A entrega usa o esquema existente.

## Visitas conjuntas em Climatização

Em **Planejamento de manutenção**, abra **Visitas conjuntas**. Use **Nova visita** para vincular ordens existentes ou gerar ordens para os equipamentos do mesmo local. Informe a data e defina o técnico antes de registrar a chegada. O cadastro e a edição usam o mesmo formulário até a chegada. As ordens geradas pela automação preventiva entram em visitas por filial, local, data e técnico.

A chegada libera a execução das ordens. Cada ordem usa as regras e aprovações da empresa. Quando todas tiverem execução registrada, informe o nome de quem assina, registre o resumo e confirme a assinatura. O PDF da visita fica disponível na ficha. O cancelamento antes da chegada conserva o histórico e libera as ordens para novo agendamento.

A migração 42 cria `climatizacao_visita_conjunta_clima` e `climatizacao_visita_conjunta_ordem_clima`. A conta web precisa ler, criar e atualizar as duas tabelas. A conta worker precisa ler, criar e atualizar visitas e ler e criar seus vínculos com ordens. Inclua as tabelas no backup do segmento. A API usa `/climatizacao/api/v1/agenda/visitas`.

## Hoje em Climatização

Abra **Hoje** no menu ou **Acompanhar o dia** na visão geral. A página organiza as ordens previstas para a data de São Paulo e as vencidas ainda sem execução. Horários e links vêm da agenda ou da visita conjunta ativa. **Atenção agora** abre a ficha de cada alarme operacional ativo ou rotina vencida. O técnico vê as ordens e rotinas atribuídas a ele. O monitoramento segue a permissão de Operações da filial.

A página e a API `/climatizacao/api/v1/hoje` usam os dados existentes no `tonni_core`. Os parâmetros `hoje` e `pendentes` paginam as listas de forma independente. A data informada no prazo da ordem é preservada na leitura, inclusive nos períodos históricos de horário de verão.

## Fechamento do mês em Climatização

Na etapa **Cobrança** da ordem, selecione **Incluir no fechamento do mês** e informe o valor. O vencimento da cobrança consolidada será informado no fechamento. A forma padrão é **Cobrança individual**, com vencimento na própria ordem. Aprovações e valores trazidos de orçamentos continuam válidos.

No menu financeiro, abra **Fechamento do mês**, escolha o cliente e consulte as ordens. O período considera a data da conclusão. Selecione as ordens, confira o valor sugerido e informe o valor a cobrar e o vencimento. O fechamento grava um lançamento com a lista e os valores de origem das ordens. Se outra cobrança retirar uma ordem da seleção antes da confirmação, confira as ordens restantes e o novo valor sugerido antes de salvar novamente. Abra o formulário na empresa e na filial que devem receber o lançamento. Use a ficha para consultar o PDF, registrar a baixa ou preparar a NFS-e, conforme suas permissões. Pix e boleto podem ser informados como forma de baixa.

Para substituir um fechamento, cancele-o após estornar as baixas ativas e arquivar eventual preparação fiscal que possa ser arquivada. O histórico mantém as ordens originais e a seleção volta a ficar disponível. A restauração depende de as ordens estarem livres de outro lançamento. A preparação fiscal pode ser restaurada depois que a cobrança estiver ativa.

A migração 43 cria `climatizacao_fechamento_clima` e `climatizacao_fechamento_ordem_clima`. A conta web precisa ler e inserir cabeçalhos e ler, inserir e atualizar os vínculos. Inclua ambas no backup. A API autenticada de seleção e confirmação usa `/climatizacao/api/v1/recebimentos/fechamento`.

## Planos de manutenção emitidos em Climatização

Em **Planejamento de manutenção**, abra **Planos de manutenção (PDF)**. Pesquise por cliente, local ou número e filtre pela situação. **Gerar plano de manutenção** abre a seleção de locais ativos da filial. No local escolhido, informe atividade, validade e observações. Revise os equipamentos, as rotinas e os indicadores das ordens concluídas, confira a prévia e confirme a emissão. Com permissão financeira, é possível incluir os custos.

O PDF fica disponível na carteira e no histórico do local. Para corrigir ou renovar, emita outra versão do mesmo local com a mesma opção de inclusão de custos. A emissão anterior indica que foi substituída e mostra seu sucessor. Para invalidar um documento, escolha **Revogar emissão** no histórico e informe o motivo. Cada PDF mantém seu conteúdo original. Nas novas emissões, o QR e o código de verificação permitem consultar número, validade, situação e sucessor da emissão.

## Vencimentos de Climatização

Em **Planejamento de manutenção**, abra **Vencimentos**. A consulta reúne a última emissão do PMOC, contratos ativos, próximas datas de rotinas aplicáveis, garantias emitidas e orçamentos ainda abertos. Selecione a janela de prazos futuros, filtre por situação ou tipo e procure pelo cliente, pelo nome do registro ou por um código. O painel apresenta hoje e os prazos futuros primeiro. Os vencidos aparecem do mais recente ao mais antigo. Abra o registro para tratar o prazo na própria ficha.

A consulta usa a filial atual e as permissões da origem. Contratos exigem perfil Administrador. Para técnicos, as rotinas e garantias são limitadas aos respectivos vínculos e o PMOC exige Relatórios. A categoria Orçamentos depende do acesso aos orçamentos, que inclui Financeiro. O painel apresenta datas e identificação dos registros. A API autenticada usa `GET /climatizacao/api/v1/vencimentos` com `q`, `tipo`, `situacao`, `dias`, `p` e `tamanho`.

## Cadastro rápido de PMOC em Climatização

Na carteira de **PMOC por local**, abra **Cadastro rápido**. Escolha um cliente existente e um local ou cadastre um novo cliente ou local. Informe a atividade do local e, se souber, o CEP. Selecione os equipamentos existentes ou adicione tipos, fabricantes, ambientes, capacidades e quantidades. Sem capacidade informada, o equipamento pode entrar no rascunho. Complete a capacidade ou a faixa de temperatura antes da emissão.

Informe quem responde pelo imóvel e o vínculo correspondente. O Tonni sugere uma inspeção preventiva manual para cada equipamento sem rotina, com frequência inicial trimestral. Confirme ou altere o técnico e a frequência, ou desmarque a preparação de rotinas. Revise o procedimento segundo o equipamento. As rotinas existentes são preservadas e o cadastro rápido usa o modo manual.

Use **Conferir cadastro** para revisar a capacidade informada, a quantidade de equipamentos e as rotinas a criar. **Salvar rascunho** grava os cadastros e o PMOC da filial em uma transação. A ficha abre com vigência inicial de doze meses e orientações de emergência editáveis. Complete os dados técnicos, confira a prévia e emita pela própria ficha. A API usa `POST /climatizacao/api/v1/pmoc/rapido/previa` para conferir e `POST /climatizacao/api/v1/pmoc/rapido` para salvar com o código da conferência.

## Catálogo de serviços de Climatização

Abra **Catálogo de serviços** na filial em uso. Use a busca por nome, código ou unidade, os filtros de situação e a paginação. Em **Novo serviço** ou **Editar serviço**, informe o nome e escolha **Hora**, **Serviço** ou **Visita**. O valor padrão é opcional. Alterne **Serviço ativo** para inativar ou reativar. A consulta exige Operações, a exibição dos valores exige Financeiro e a edição exige um administrador com as duas permissões e acesso de edição financeira.

No orçamento, escolha **Serviço** como categoria do item e selecione um serviço ativo. O formulário sugere a descrição e, quando cadastrado, o preço unitário. Revise os campos e informe a quantidade. Você pode editar a descrição e o preço sugeridos ou lançar um serviço avulso. O Tonni grava a unidade de cobrança da seleção junto com os valores escolhidos para a linha. A ficha e o PDF do orçamento mostram a unidade. A ordem originada também mostra a unidade, preservada na proposta de origem. Um serviço inativado sai das novas seleções e permanece nos orçamentos que já o usaram.

A migração 85 → 86 cria `climatizacao_servico_catalogo_clima`. A conta web precisa de `SELECT, INSERT, UPDATE` na tabela, incluída no backup do segmento. A API autenticada atende em `/climatizacao/api/v1/servicos`. As opções também aparecem em `GET /climatizacao/api/v1/orcamentos/opcoes`. Envie `serviceId` na linha de categoria Serviço quando houver vínculo com o catálogo. O servidor registra a unidade a partir da filial e conserva os itens avulsos das versões anteriores.

## Carteira de técnicos de Climatização

Abra **Carteira de técnicos** pelo menu da filial. Use a busca e os filtros de ativos e inativos. **Novo técnico** e **Editar técnico** abrem o mesmo formulário. Informe pelo menos o nome e, quando disponíveis, especialidade, celular, e-mail, CREA ou CRT, CPF e data de contratação. A ficha mostra apenas os quatro dígitos finais do CPF. Para inativar ou reativar a ficha, altere **Técnico ativo na carteira**.

Você pode usar a ficha sem conta, vincular um Técnico disponível na filial ou salvar o e-mail e abrir **Convidar para acessar** pela ficha. O aceite liga a conta automaticamente. Gerencie a revogação do convite em **Equipe e convites** e as permissões da conta em **Permissões**. Um convite pendente precisa ser revogado antes de alterar o e-mail, a conta ou a situação da ficha. A gestão da ficha e a concessão de acesso seguem as permissões da filial.

Com permissão financeira, confira a comissão na ficha. Um administrador com edição financeira pode salvar uma previsão para o técnico sem conta. Depois que houver um vínculo, revise e aplique o percentual na edição. Use zero para desativar a regra percentual. O custo por OS usa a regra financeira de Climatização. Edite regras de valor fixo em **Custos, deslocamento e comissões**.

A migração 84 → 85 cria `climatizacao_tecnico_clima`. A conta web recebe `SELECT, INSERT, UPDATE` na nova tabela. O backup de Climatização deve incluir a tabela e o diretório de chaves usado para cifrar o CPF. A API autenticada oferece listagem, consulta, cadastro e edição em `/climatizacao/api/v1/tecnicos`.

## Relatórios do período em Climatização

Abra **Relatórios → Relatórios do período**. A carteira tem busca por título, cliente e código, seleção da página e arquivamento ou restauração em lote. Em **Novo relatório do período**, escolha o cliente da filial e as datas. **Buscar OS** lista até 100 ordens concluídas no intervalo e marca as que aparecem na consulta. Desmarque as que não devem entrar. Para períodos com mais ordens, ajuste o intervalo. Dê um título ao relatório, escolha as seções e salve o rascunho. O mesmo formulário edita os rascunhos. O período é inclusivo pela data de conclusão no horário de São Paulo.

Na ficha, use **Preparar emissão** e confira a prévia em PDF. Se a seleção, os dados das ordens ou a marca mudarem, faça uma nova conferência antes de emitir. O PDF emitido é preservado. Relatórios arquivados continuam disponíveis nas filiais e perfis autorizados. O técnico trabalha com seus relatórios e ordens atribuídas. **Valor do serviço** exige permissão financeira. A carteira oferece um PDF fictício em **Ver relatório de exemplo**.

A migração 83 → 84 cria as duas tabelas da carteira e seus vínculos. O provisionador MySQL concede `SELECT, INSERT, UPDATE` em `climatizacao_relatorio_periodo_clima` e `SELECT, INSERT, DELETE` em `climatizacao_relatorio_periodo_ordem_clima` à conta web de Climatização. Inclua ambas no backup do segmento.

A API em `/climatizacao/api/v1/relatorios/consolidados` usa `GET /ordens` para a seleção e `GET /{id}/previa` para a prévia. A resposta da prévia inclui `X-Tonni-Relatorio-Digest` e `X-Tonni-Relatorio-Versao`. Envie os dois valores como `digest` e `version` em `POST /{id}/emitir`. O documento preservado fica em `GET /{id}/pdf`.

## Personalizar o relatório de OS em Climatização

Abra **Personalizar relatório de OS** pelo menu. Consulte a marca em **Minha empresa → Marca**. Habilite ou oculte as seções e use **Subir**, **Descer** ou arraste para organizar a ordem. A prévia acompanha as escolhas. **Visualizar exemplo em PDF** usa dados fictícios e a marca da empresa. O rodapé aceita até 160 caracteres.

Novos relatórios de manutenção usam as seções salvas. O PDF já emitido permanece disponível com sua revisão. Fotos e assinaturas da ordem aparecem nas seções próprias. Incluir **Valor do serviço** exige permissão financeira, assim como baixar um PDF emitido com essa seção. A API usa `GET` e `PUT /climatizacao/api/v1/configuracoes/relatorio-os` e `POST /climatizacao/api/v1/configuracoes/relatorio-os/previa`.

**Preparar o laudo ao concluir a OS em teste** funciona quando o web e o worker usam o ambiente de desenvolvimento com `Tonni__ClimateReportDeliveryTestMode=true`. O teste captura a configuração na conclusão e confere destinatário e permissões antes de preparar o PDF. O worker de preparação registra o resultado na auditoria e na fila de teste. A ativação de envio automático a clientes segue pendente de autorização.

## Estilo do orçamento em Climatização

Abra **Orçamentos → Estilo do orçamento**, ou use o atalho no menu. Administradores com acesso de edição às configurações da empresa podem escolher **Institucional (claro)** ou **Marca forte (escuro)** para a matriz e suas filiais. Quem pode apenas consultar as configurações vê a opção aplicada. Os dois estilos usam a cor da marca no cabeçalho do PDF e na tela pública de consulta do orçamento.

O PDF de um rascunho segue a configuração atual. Ao apresentar o orçamento, o Tonni guarda o estilo e a cor. O link público usa a apresentação da proposta e entrega a cópia do PDF guardada na emissão do link. Se a proposta voltar para rascunho, o link anterior é revogado e a próxima apresentação usa a configuração atual. Propostas apresentadas ou encerradas antes da atualização preservam o formato de origem até uma nova apresentação. `GET` e `PUT /climatizacao/api/v1/configuracoes/estilo-orcamento` consultam e ajustam a opção com controle de versão.

## Pix e maquininha em Climatização

Em **Orçamentos**, abra **Pix e maquininha**. Administradores com Operações e Financeiro podem configurar uma chave da filial. Selecione o tipo e preencha a chave, o nome e a cidade do recebedor. O histórico mostra data, responsável e versões mascaradas da chave. Para ajustar o cartão, habilite a exibição e informe o acréscimo total de cada opção, de uma a doze parcelas.

Ao marcar um orçamento como **Apresentado**, o Tonni aplica a configuração da filial. Em **Pix**, o QR e o copia e cola usam o valor final do orçamento. Em **Cartão**, as taxas são preservadas e o cálculo distribui os centavos entre as parcelas de forma que a soma coincida com o total. O PDF e o link do portal exibem as mesmas condições. As opções são informativas e o recebimento continua pelo fluxo financeiro da filial.

Trocar ou retirar a chave revoga os links ativos que exibiam o QR anterior. Para apresentar um orçamento com a nova chave, volte ao rascunho, apresente-o novamente e gere outro link. Se o cliente já tiver baixado o PDF ou copiado o QR anterior, envie o documento atualizado. Inclua no backup o banco e as chaves de proteção de dados do segmento. A restauração da chave Pix criptografada depende dos dois.

A migração 44 cria `climatizacao_pagamento_orcamento_clima` e `climatizacao_pagamento_orcamento_clima_historico`, amplia a tabela de orçamentos e acrescenta a revisão do pagamento aos links do portal. A conta web precisa ler, inserir e atualizar configurações e ler e inserir histórico. A página e a API autenticada usam `/climatizacao/configuracoes/pix-e-maquininha` e `/climatizacao/api/v1/configuracoes/pix-e-maquininha`.

## Planos de manutenção em Climatização

No menu **Planejamento de manutenção**, abra **Planos de manutenção** para buscar por nome, tipo de equipamento ou situação. Use **Novo plano** ou **Editar plano** para informar a frequência padrão, a situação, os tipos de equipamento e os itens. Cada item registra a atividade, o componente, a categoria, quem executa e o que ocorre ao vencer. Ele pode seguir a frequência do plano, ter uma frequência própria, vencer por horas de uso ou entrar em todos os atendimentos do plano. Um plano sem tipos marcados é compatível com todos os tipos.

Na ficha do equipamento, abra **Planos compatíveis**. O Tonni sugere primeiro o plano ativo com a menor quantidade de tipos compatíveis. Em **Aplicar a equipamento**, confirme o equipamento, o responsável, a primeira data e, quando houver, o contrato que cobre o equipamento. As rotinas são agrupadas pela cadência, pelo executor e pela ação ao vencer. **Só me avisar** mostra a rotina pendente no painel **Hoje**. **Abrir OS automática** aciona o worker quando a rotina vence. A geração automática é oferecida para atividades da equipe interna.

Para itens vencidos por uso, registre antes a leitura inicial em **Horímetro** na ficha do equipamento. As leituras posteriores são acumuladas, com autor e data. Ao atingir a meta, o Tonni libera o ciclo. Após gerar a ordem, soma o intervalo à leitura atingida para calcular a próxima meta. As rotinas por calendário aparecem na previsão do PMOC. Para as rotinas por horas, a previsão inclui o ciclo quando a leitura já atingiu a meta.

A aplicação fixa a revisão usada e o checklist da rotina. Alterar ou inativar um plano preserva as aplicações e ordens anteriores. Para atualizar um equipamento, abra o plano ativo e marque **Substituir a aplicação ativa deste plano no equipamento**. O Tonni arquiva as rotinas anteriores e cria as novas. O histórico preserva os vínculos da revisão, da aplicação e da ordem.

A migração 45 cria `climatizacao_plano_manutencao_clima`, `climatizacao_plano_manutencao_clima_revisao`, `climatizacao_aplicacao_plano_clima` e `climatizacao_leitura_horimetro_clima`. A web lê e grava os quatro registros com as permissões de cada operação. O worker precisa ler o horímetro para gerar ordens por horas. As rotas ficam em `/climatizacao/planos-manutencao` e `/climatizacao/equipamentos/{id}/horimetro`, com equivalentes em `/climatizacao/api/v1`.

## PMOC por local em Climatização

Em **Planejamento de manutenção**, abra **PMOC por local**. A carteira pode ser filtrada por cliente, local, código e situação. A ficha do local também abre a carteira já filtrada. **Novo PMOC** e **Editar PMOC** usam o mesmo formulário. Para iniciar com um cadastro novo, use **Cadastrar cliente** e **Cadastrar local**. Ao salvar, os cadastros voltam ao PMOC com o contexto preenchido.

A ficha usa os equipamentos ativos do local e as rotinas da filial que cobrem o período. Selecione os equipamentos, informe a atividade do local, o vínculo do responsável pelo imóvel, a vigência, o responsável técnico, o registro profissional, a referência da responsabilidade técnica e os procedimentos de emergência. O formulário aproveita os dados dos ambientes, capacidades informadas e procedimentos de manutenção, inclusive os checklists das rotinas geradas por planos. As referências de campos incluem a lei do PMOC e o formulário de identificação de ambientes e responsáveis. [Lei nº 13.589/2018](https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13589.htm) · [Anexo I da Portaria nº 3.523/1998](https://bvsms.saude.gov.br/bvs/saudelegis/gm/1998/anexo/anexo_prt3523_28_08_1998.pdf)

Salve o rascunho e use **Conferir prévia**. A prévia lista as pendências e mostra o conteúdo do PDF. Confirme os dados e emita. O Tonni grava o arquivo e os dados usados na emissão. Alterações de cadastro, de rotinas e de rascunho entram nas próximas emissões. O registro profissional e a referência são informados pela filial. A assinatura e o registro do documento de responsabilidade técnica seguem o processo do profissional.

O histórico mantém versões, autores, vigência, PDFs e motivos de revogação. **Compartilhar no portal** cria um link com vencimento limitado à validade da emissão. O arquivamento da ficha ou a revogação de uma emissão encerra os links afetados. A consulta autorizada ao histórico e ao PDF original continua disponível na filial.

A migração 46 cria `climatizacao_pmoc_local_clima` e `climatizacao_pmoc_local_clima_emissao` e acrescenta a origem de PMOC aos links da carteira de documentos. A conta web precisa ler, inserir e atualizar as duas novas tabelas. Preserve a base e as chaves do ambiente no backup. A carteira usa `/climatizacao/pmoc` e `/climatizacao/api/v1/pmoc`. Rascunho e emissão exigem Administrador com Operações. Consulta exige Operações e, para técnicos, Relatórios. O portal permite apenas o acesso ao PDF vinculado ao link.

## Quadro de ordens de serviço em Climatização

Abra **Quadro de ordens** no menu Operação ou a partir da lista de ordens. As colunas usam a situação registrada e as evidências de cada serviço. A ordem concluída fica em **Concluída**, a ordem com pendência aberta em **Aguardando peça**, a que tem chegada confirmada em visita conjunta ou execução registrada em **Em atendimento**, a que tem agendamento ativo em **Agendada** e as demais em **Aberta**. Cada coluna pagina seus resultados. A busca considera código, assunto ou cliente. O filtro de datas considera o prazo informado na ordem.

Na ficha, abra **Peças da ordem** para registrar a quantidade e o motivo. Selecione uma peça ativa do estoque ou informe o nome e a unidade de uma peça avulsa. É possível acompanhar mais de uma pendência por ordem. Uma pendência aberta impede o encerramento da execução e a conclusão da ordem. A confirmação de disponibilidade exige saldo suficiente para uma peça vinculada ou conferência de disponibilidade de uma peça avulsa. Para cancelar, informe o motivo. O saldo muda nas movimentações de estoque. A liberação confirma a disponibilidade. O histórico mostra autores, datas, ações e justificativas.

O quadro e o histórico exigem Operações na filial atual. Técnicos consultam suas ordens atribuídas. Administradores e técnicos com Operações podem registrar pendências e, para confirmar ou cancelar, precisam manter acesso à ordem. A migração 47 cria `climatizacao_pendencia_peca_ordem_clima` no MySQL compartilhado e concede leitura e gravação à aplicação. As rotas usam `/climatizacao/ordens/quadro` e `/climatizacao/ordens/{id}/pecas`, com endpoints correspondentes em `/climatizacao/api/v1`.

## Nova ordem de serviço em Climatização

Abra **Nova ordem de serviço** na lista ou no quadro de ordens. Selecione se o serviço é para executar ou já foi realizado. Selecione o cliente e um de seus locais ativos na filial. O ambiente e o equipamento são opcionais. Quando um equipamento é selecionado, a ordem usa o ambiente em que ele está instalado. Informe título, categoria, prioridade e descrição do problema. As observações são opcionais. A ficha conserva o local e o ambiente usados na abertura.

Para uma execução futura, o administrador pode indicar o responsável e reservar um horário na agenda ao salvar. A duração padrão é de 60 minutos. Quando informado, o prazo pode ficar depois da data agendada. Sem prazo explícito, usa-se o dia da visita ou o dia atual. A reserva e a ordem são gravadas juntas. Se a agenda recusar o horário, o formulário mantém os dados digitados. Na ficha, abra a agenda para mudar o horário ou o profissional. O técnico sem perfil administrador assume as ordens que abre e pode consultar as que lhe foram atribuídas.

Para um serviço já realizado, informe a data, o horário se conhecido e o serviço executado. O registro aparece em **Manutenções realizadas**. Com as regras padrão, a ordem conclui na data do atendimento e disponibiliza o relatório técnico. Com regras de aprovação, etapas personalizadas ou evidências obrigatórias ainda pendentes, a visita fica registrada e a ordem aguarda a conclusão das etapas aplicáveis. Em **Editar ordem de serviço**, revise o título, a prioridade, a descrição e as observações. A categoria permanece fixa quando já existe visita agendada ou execução registrada. **Cancelar** volta à lista no cadastro e à ficha na edição, com os filtros da origem.

A migração 48 acrescenta `climatizacao_abertura_ordem_clima` ao MySQL `tonni_core`. A API `POST /climatizacao/api/v1/ordens/abertura` recebe o identificador da operação, a classificação, a localização e os dados opcionais de agenda ou execução. O mesmo envio retorna a ordem original. `GET /climatizacao/api/v1/ordens/abertura/opcoes` lista apenas as opções ativas da filial. A consulta à ordem devolve os dados em `climateOpening`. A edição via API aceita `climateFields` e usa a versão atual da ordem.

## Novo orçamento em Climatização

Na carteira de orçamentos, abra **Novo orçamento**. Selecione o cliente, o local e, quando necessário, o equipamento. Ao escolher o equipamento primeiro, o formulário preenche o local. A combinação deve pertencer ao mesmo cliente e à filial atual. Para orçamento com conversão automática ou contrato, informe um equipamento. Cadastro e edição do rascunho usam a mesma página.

Adicione serviços, peças ou outros itens. Uma peça pode ser avulsa ou vinculada ao estoque ativo e compatível com o cliente e o modelo. O orçamento fixa a descrição, o código, a unidade, a quantidade e o preço informado. A edição recalcula o total com descontos e acréscimos, e o servidor valida os valores antes da gravação. O estoque é atualizado quando a equipe registra a movimentação no fluxo de execução.

Informe a data de validade ou a quantidade de dias a partir da data atual. A proposta pode registrar data e horário previstos, técnico, forma e condições de pagamento, prazo de execução, garantia e observações. O PDF leva as observações para o cliente. As notas internas ficam na ficha autenticada. O link compartilhado disponibiliza o PDF da apresentação dentro da validade comercial. Voltar ao rascunho, recusar ou cancelar revoga a cópia compartilhada.

Ao marcar como apresentado e registrar o aceite informado pelo cliente, a opção de conversão automática cria uma ordem com o local, o equipamento, os itens, o valor e a previsão aprovados. A previsão de horário aparece na ordem e preenche o horário sugerido na agenda quando a data coincide. A reserva é confirmada pelo agendamento. A conversão manual também leva o local para a etapa de atendimento quando o orçamento foi feito sem equipamento.

A migração 49 inclui o horário previsto e as condições públicas em `climatizacao_orcamento_clima`, com chave de filial para o local. A API em `/climatizacao/api/v1/orcamentos` aceita `placeId`, `executionTime`, `paymentTerms`, `customerNotes` e `stockPartId` em cada peça. As opções ativas são consultadas em `/climatizacao/api/v1/orcamentos/opcoes`. O perfil Administrador precisa das permissões Operações e Financeiro para gerir propostas.

## Espaço do Cliente em Climatização

Na ficha ativa em **Clientes**, abra **Espaço do cliente**. As abas mostram visão geral, locais e equipamentos, acessos e alertas. Para administrar os acessos, é necessário perfil Administrador com **Clientes** e **Operações** na filial. **Convidar usuário** e **Editar** usam o mesmo formulário. Informe nome, e-mail e, opcionalmente, um local. A opção geral inclui todos os locais ativos daquele cliente na filial. A lista registra a situação e o último acesso. Use **Copiar endereço de entrada** para compartilhar o endereço, ou envie o convite pela fila de e-mail.

O convidado tem sete dias para ativar o acesso. Na tela do Espaço do Cliente, solicita um link no e-mail cadastrado. O código vale 15 minutos, funciona uma única vez e inicia uma sessão de até oito horas. O painel mostra somente os locais, equipamentos ativos e alertas reais autorizados. Os filtros consultam local e situação. Revogar o acesso ou mudar o local encerra as sessões existentes. A consulta seguinte revalida cliente, filial e escopo, e a auditoria registra convite, alterações, entrada, consulta, saída e revogação.

A migração 50 cria `climatizacao_acesso_cliente_clima` e `climatizacao_sessao_cliente_clima`. A API administrativa usa `/climatizacao/api/v1/clientes/{cliente}/espaco`, e a entrada do cliente usa `/climatizacao/espaco-cliente/{cliente}/entrar`. Configure a origem pública de Climatização, as mesmas chaves para web e worker e o provedor do e-mail transacional. A fila usa o serviço de e-mail da identidade. Os links de PDF já publicados continuam no portal de documentos.

## Locais atendidos em Climatização

Abra **Ativos e locais → Locais atendidos**. A busca aceita nome do local, nome do cliente, endereço, município ou sigla da UF. Combine com os filtros de cliente e situação. Os totais de **Todos**, **Ativos** e **Inativos** seguem a busca e o cliente escolhidos. A lista aceita 10, 25, 30, 50 ou 100 registros por página. **Remover filtro de cliente** preserva os demais filtros. **Limpar filtros** volta à lista da filial.

**Cadastrar local** e **Editar** usam o mesmo formulário. Município e UF são opcionais. Os endereços antigos aparecem com **Não informado** na coluna Cidade/UF até que a ficha seja atualizada. Para quem tem permissão de consultar PMOC, a lista e a ficha mostram o estado da emissão mais recente de cada plano. Quando há mais de um plano para o local, tem prioridade aquele vigente. **Sem PMOC** abre a lista de planos daquele local. O vínculo do cliente com a filial e as dependências de ambientes continuam valendo para arquivar e restaurar.

## Ambientes climatizados

Abra **Ativos e locais → Ambientes climatizados**. A carteira aceita busca por ambiente, uso ou vínculo e filtros de cliente, local, tipo e situação. A página exibe o tipo e a faixa de temperatura quando cadastrados. Para localizar ambientes antigos ainda sem tipo, filtre **Não informado**. O cadastro pode ser aberto da lista ou da ficha de um local ativo, que já preenche o vínculo. Para um ambiente de teste ou ainda sem cliente, abra pela lista e escolha **Sem local**. A ficha e a carteira mostram esse estado. Use **Editar ou vincular local** para selecionar um local ativo com cliente ativo na mesma filial. A ficha conserva seu identificador e os dados preenchidos.

Cadastro e edição usam a mesma página. Informe a área diretamente ou expanda **Calcular pela largura e pelo comprimento**. Ao preencher as duas medidas, a página salva a área calculada em metros quadrados. A ocupação simultânea usa a soma dos ocupantes fixos e flutuantes quando informados. Para registrar a faixa térmica, preencha os dois limites, com o inferior abaixo do superior. Quando houver uma temperatura de referência junto à faixa, ela deve estar entre os limites. Temperaturas e umidade aceitam casas decimais com vírgula.

A ficha permite consultar o local, os equipamentos e sensores. Para alterar a situação de vários ambientes, marque as linhas na carteira ou use **Selecionar todos os ambientes da página**. Escolha **Arquivar selecionados** ou **Restaurar selecionados**. Os filtros são preservados. A gestão de ativos é exigida na filial. Um equipamento ativo ou uma visita aberta impede o arquivamento do lote. Ao restaurar um ambiente vinculado, o local e o cliente precisam estar ativos. O sistema confere as revisões antes de gravar todas as alterações e registra cada mudança na auditoria.

Na API, use POST em `/climatizacao/api/v1/ativos/ambientes/situacao-em-lote` com `active` e `selected`. Cada item de `selected` contém `id` e `version`. A resposta `changed` informa quantos ambientes mudaram de situação. A próxima emissão do PMOC por local incorpora os dados registrados no ambiente. As emissões anteriores permanecem disponíveis com seus próprios dados.

O vínculo com um local ativo libera a seleção do ambiente no cadastro de equipamentos, na agenda, no monitoramento e nos fluxos de PMOC que dependem do cliente. A comparação de capacidade térmica pode usar um ambiente sem local. Na API, omita `parentId` ou envie nulo na criação sem local. Para vincular, envie o identificador do local no PUT do ambiente, com a versão atual.

A migração 79 → 80 torna `climatizacao_ambiente_climatizado.place_id` opcional. Execute `--migrate` para Climatização antes de atualizar a aplicação. A chave composta continua exigindo a mesma empresa e filial para vínculos informados.

## Carteira de equipamentos de Climatização

Abra **Ativos e locais → Equipamentos de climatização**, **Equipamentos do cliente** na ficha do cliente ou **Equipamentos do ambiente** na ficha do ambiente. Busque por identificação, série, modelo, fabricante ou vínculo. Combine a busca com cliente, ambiente e situação. Use **Remover filtro de cliente** para preservar os outros filtros e **Limpar filtros** para voltar à carteira da filial.

Cadastro e edição usam a mesma página. Escolha o **Local** e selecione um **Ambiente** disponível nesse local. Para usar o ambiente padrão, deixe **Geral (automático)**. O Tonni cria ou reaproveita o Geral da filial ao salvar e registra a criação na auditoria. Se o Geral estiver arquivado, reative-o em **Ambientes** ou escolha outro ambiente ativo. Pela ficha do local, o **Local** vem preenchido. Pela ficha do ambiente, os dois vínculos vêm preenchidos. Pesquise o modelo ou filtre por fabricante e tipo. Preencha uma identificação própria ou deixe em branco para gerar o próximo código da filial. A ficha de um equipamento existente conserva sua identificação. A garantia do equipamento pode ser informada por data. Os termos de garantia de serviço continuam na operação de pós-atendimento.

Em **Modelos, fabricantes e tipos**, use **Favoritar** na lista ou na ficha de um modelo. A preferência pertence ao usuário na empresa e filial atuais. **Só favoritos** pode ser combinado com busca, fabricante, tipo e situação. O filtro também está no seletor de modelo do equipamento. O modelo selecionado continua visível ao aplicar filtros e os filtros voltam quando o cadastro relacionado devolve o rascunho.

A API `GET /climatizacao/api/v1/ativos/modelos-equipamentos/carteira` aceita `q`, `pai`, `fabricante`, `tipoModelo`, `favoritos`, `situacao`, `tamanho` e `p`. Para alterar um favorito, envie `favorite` em `PUT /climatizacao/api/v1/ativos/modelos-equipamentos/{id}/favorito`. A migração 75 → 76 acrescenta a tabela de favoritos. A API e a tela exigem **Operações** na filial.

Use **Cadastrar ambiente** ou **Cadastrar modelo** para criar um vínculo durante o preenchimento. O cadastro relacionado abre em página inteira. O formulário de ambiente sugere o local selecionado no equipamento. No cadastro de modelo, os atalhos para fabricante e tipo mantêm o rascunho do modelo e o equipamento de origem. Ao salvar, o novo vínculo aparece selecionado na página do equipamento. **Cancelar** volta com a seleção e os dados que estavam preenchidos.

Na API de equipamentos, envie `placeId` sem `parentId` para usar o Geral. Para escolher um ambiente, envie seu ID em `parentId`. Quando os dois campos forem enviados, o ambiente precisa pertencer ao local indicado.

O fluxo serve para cadastro, edição e vinculação de ficha antiga. O rascunho pertence ao usuário, à empresa e à filial e dura até 20 minutos. Em caso de edição concorrente, reabra a ficha atual para revisar a alteração. O equipamento é gravado ao usar **Salvar** no próprio formulário.

Em **Ler plaqueta**, selecione uma foto PNG, JPEG ou WebP de até 8 MB. Confira as sugestões de modelo, série, capacidade, refrigerante, tensão e corrente. Se houver uma correspondência única com um modelo ativo da filial, ele pode ser selecionado no formulário. O texto de um modelo ainda sem correspondência pode ser usado na busca do catálogo. Marque os dados que deseja aproveitar e use **Aplicar selecionados**. O formulário mantém valores digitados quando a sugestão conflitante fica desmarcada. O equipamento é gravado ao usar **Salvar**.

A leitura usa o ambiente Python do Cadastro assistido indicado em `Tonni__ImportacaoClima__Python`. A imagem é verificada, processada no servidor e excluída ao terminar a leitura. A API `POST /climatizacao/api/v1/ativos/equipamentos/ler-plaqueta` recebe o campo multipart `foto`, exige **Operações** na filial e devolve as sugestões. O preenchimento manual fica disponível quando o leitor está indisponível.

Em **Dados técnicos**, use **Adicionar campo** para registrar um nome e um valor próprios daquele equipamento. Use **Remover campo** para retirar uma linha. A gravação acontece em **Salvar**. Os campos aparecem na ficha e no PDF e voltam ao formulário ao retornar de um cadastro relacionado. Podem ser preenchidos até 12 campos, com nomes distintos de até 80 caracteres e valores de até 240.

Na API de equipamentos, `equipment.additionalFields` recebe uma lista ordenada de pares `name` e `value`. Omitir a propriedade em uma edição preserva os campos existentes. Enviar uma lista vazia remove todos. As permissões e a versão do equipamento valem também para esses campos. A migração 76 → 77 acrescenta a coluna opcional aos equipamentos de Climatização.

Informe a capacidade da plaqueta e sua unidade como referência do cadastro. Ordens, cálculos e documentos usam a capacidade operacional em BTU/h, preenchida diretamente ou herdada do modelo. O cadastro registra o modo de funcionamento para consulta pela equipe. O valor de reposição estimado aparece na ficha para quem tem permissão financeira e cada consulta registra autor, horário e equipamento na auditoria.

## Carteira de ordens de serviço em Climatização

Abra **Ordem de manutenção** ou a carteira pela ficha do cliente. Busque por código, título ou cliente e filtre por cliente, técnico e situação. **Atrasadas** mostra as ordens abertas cujo dia do prazo já passou. **Sem técnico** consulta as ordens que ainda aguardam atribuição. Os estados de execução e de peças seguem o quadro de ordens. Ao editar ou abrir uma ficha, **Voltar à lista** preserva o recorte.

Quem tem permissão financeira pode usar **A cobrar** para acompanhar ordens prontas para fechamento e lançamentos com saldo pendente. Para preparar um fechamento coletivo, filtre um cliente, selecione as ordens elegíveis da página e abra **Preparar fechamento das selecionadas**. A página de fechamento carrega as ordens marcadas, calcula o total e confere a elegibilidade novamente ao confirmar. Após a baixa integral, as ordens deixam de aparecer em **A cobrar**.

Abra **Configurações desta tela** na carteira para escolher quais colunas opcionais aparecem e a quantidade padrão de ordens por página (10, 25, 30, 50 ou 100). Número, título e ações ficam visíveis. As escolhas ficam na sua conta de Climatização. **Salvar preferências** e **Restaurar padrão** voltam à primeira página com os filtros atuais. A quantidade escolhida no filtro vale para aquela consulta. A API usa a mesma quantidade padrão quando `tamanho` é omitido. `GET` e `PUT /climatizacao/api/v1/ordens/carteira/preferencias` consultam e alteram a preferência pessoal com controle de versão e acesso à carteira na filial atual.

## Lançamentos de Climatização

Abra **Lançamentos de Climatização** no menu ou use o atalho na ficha de um cliente, de uma ordem ou de um contrato. Busque por código, cliente, descrição ou categoria. Combine os filtros de cliente, tipo, origem, situação e vencimento. **Este mês** e **Mês passado** usam a data de vencimento no horário local. **Qualquer data** abre o período sem limites. **Remover filtro de cliente** conserva os demais filtros.

A lista, a API e o CSV usam os mesmos critérios. O CSV inclui todos os resultados do recorte, até o limite de exportação. A ficha mostra a origem e o histórico de baixas. Cadastro e edição usam o mesmo formulário. Ao cadastrar uma despesa pela ordem, o formulário carrega a ordem e o cliente. Quando o cadastro começa pela carteira filtrada, o cliente ativo do filtro aparece selecionado. Ao voltar à lista, a busca, o período, os filtros e a página são recuperados.

## Placas de Climatização

Abra **Monitoramento → Placas**. Busque por identificador, modelo ou número de série. Combine os filtros de cliente e modelo e escolha a quantidade por página. A ficha mostra sensor, equipamento, local, firmware e última comunicação. Os campos de firmware e sinal dependem dos dados enviados pelo coletor.

Cadastre primeiro um sensor de conexão externa em **Sensores e conexões** e vincule-o a um equipamento ativo. **Instalar nova placa** e **Editar placa** usam a mesma página. Modelo e número de série identificam a placa no cadastro. O identificador informado no sensor é usado na transmissão. A instalação substitui o modo de autenticação por configuração de servidor daquele sensor. Gere uma credencial na ficha e atualize o coletor para restabelecer a entrada de dados. Substituir ou revogar a credencial invalida a anterior. Desativar a placa também revoga a credencial. O histórico de leituras permanece disponível.

Envie a leitura por HTTPS com `POST /climatizacao/api/v1/telemetria/{sensor}` e cabeçalho `Authorization: Bearer <credencial>`. O JSON inclui `operation` (UUID único por medição), `temperature`, `measured` (horário ISO 8601 com fuso) e `hardware` (identificador cadastrado no sensor). `firmware` e `signalDbm` são opcionais. Reenvie a mesma operação quando a rede falhar. Uma repetição devolve a leitura existente e preserva os dados de comunicação da primeira entrega. A indicação **Comunicando** começa na primeira leitura aceita com a credencial atual.

A migração 53 → 54 cria `climatizacao_placa_clima`. Inclua a tabela no backup de Climatização e conceda `SELECT`, `INSERT` e `UPDATE` à conta web do segmento. O provisionador MySQL local aplica essas permissões. A homologação precisa de um coletor e de uma placa do piloto. A gravação de firmware por cabo depende do procedimento e das ferramentas do fabricante.

## Estoque no cliente de Climatização

Na ficha do cliente, abra **Estoque do cliente**. **Saldos por local** ordena as peças pelo local de armazenamento e mostra o saldo na unidade cadastrada. Por padrão, aparecem as peças ativas. Use busca para consultar um código, nome, fornecedor ou local e abra a ficha da peça para movimentar o estoque.

**Movimentações recentes do cliente** mostra data, responsável, tipo, quantidade, saldo resultante e local da movimentação. Os movimentos anteriores à inclusão desse campo mostram o local atual da peça. Inclui lançamentos de peças arquivadas e mantém a paginação própria. Ordens e custos seguem as permissões da sessão. A API oferece a mesma consulta em `GET /climatizacao/api/v1/estoque/movimentos?cliente={id}`, com o identificador do cliente na filial.

O administrador com **Operações** abre **Dar baixa** pelo estoque do cliente ou pela ficha de uma peça vinculada. Selecione o produto, o local e a quantidade. A observação pode ficar em branco. A operação confere se a peça pertence ao cliente, se o local e a versão ainda correspondem ao cadastro e se há saldo. A página volta ao histórico com o movimento em destaque.

Com **Financeiro**, é possível indicar um custo unitário específico ou usar o custo cadastrado. O custo da baixa permanece no movimento e entra no relatório de peças. A consulta relaciona o local informado e o saldo resultante. O reenvio com o identificador e os dados já confirmados recupera a baixa existente.

A API `GET /climatizacao/api/v1/estoque/baixa-cliente/{cliente}` lista as peças ativas do cliente. O POST na mesma rota recebe `operation`, `part`, `location`, `quantity`, `unitCost`, `note` e `version` e devolve o identificador do movimento. O custo e a observação são opcionais. A migração 66 → 67 acrescenta o local histórico e a identificação do envio à tabela `climatizacao_movimento_peca_clima`.

O administrador com **Operações** pode abrir **Cadastrar peça no estoque** pela ficha do cliente. Escolha um produto ativo do estoque geral da filial ou do próprio cliente. O formulário sugere os locais atendidos e os locais encontrados no estoque desse cliente. Também aceita um local novo ou o cadastro de um produto novo. Informe quantidade positiva e, se necessário, uma observação para o histórico. A edição usa o mesmo formulário.

O cadastro copia a identificação do produto para a nova posição. Outra entrada para o mesmo produto, cliente e local soma o saldo na posição existente. O saldo da peça de origem é preservado. Produtos antigos com nomes iguais mantêm suas posições independentes. O custo em branco usa o valor cadastrado. Com **Financeiro**, informe o custo da entrada, inclusive zero. Nas reposições, esse valor fica no movimento. O custo cadastrado da peça segue editável na ficha.

`GET /climatizacao/api/v1/estoque/cadastro-cliente/{cliente}` fornece as opções autorizadas. `POST /climatizacao/api/v1/estoque` aceita `client`, `productSource`, `sourceVersion`, `location`, `opening`, `unitCost` e `openingNote` para registrar um produto selecionado. `operation` identifica o envio, e um reenvio retorna a mesma posição. A migração 67 → 68 vincula a referência de produto em `climatizacao_peca_clima` e a identificação do envio em `climatizacao_movimento_peca_clima`.

## Plano de manutenção do local em Climatização

Na ficha de **Locais atendidos**, abra **Plano de manutenção do local**. O documento reúne os equipamentos ativos e as rotinas vigentes do parque. A tela indica equipamentos sem rotina, mostra a periodicidade das atividades encontradas e oferece atalhos de cadastro. O PMOC usa sua carteira e sua emissão próprias.

Selecione a atividade do local e a validade. A tela sugere a categoria da última emissão disponível ao usuário. As observações entram no início do PDF. Gere a prévia, confira os dados e confirme para emitir. A assinatura opcional registra o operador autenticado e o horário da confirmação. Alterações nos dados da prévia exigem nova conferência. A emissão preserva o PDF e os dados utilizados.

**Mostrar o custo de manutenção do ciclo** exige permissão financeira. Soma os lançamentos de custo ativos e o custo histórico de peças das ordens concluídas nos 12 meses anteriores, incluindo as concluídas no dia da emissão. O local vem da ficha registrada na abertura da ordem. O documento informa movimentos de peças sem custo. A mesma permissão é exigida para baixar emissões que incluem custos.

A migração 54 → 55 acrescenta `climatizacao_plano_local_clima_emissao`. A conta web lê e insere nesta tabela. O provisionador local aplica as concessões. Inclua a tabela no backup do segmento. A API usa `/climatizacao/api/v1/locais/{local}/plano-manutencao` para consultar o histórico, preparar a prévia, confirmar o documento e baixar a emissão.

O PDF indica referências de manutenção e, para Alimentos, Saúde e Farmácia e drogaria, acrescenta as referências da atividade selecionada. [Lei 13.589/2018](https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13589.htm) · [RDC Anvisa 216/2004](https://bvsms.saude.gov.br/bvs/saudelegis/anvisa/2004/res0216_15_09_2004.html) · [RDC Anvisa 50/2002](https://bvsms.saude.gov.br/bvs/saudelegis/anvisa/2002/rdc0050_21_02_2002.html) · [RDC Anvisa 44/2009](https://bvsms.saude.gov.br/bvs/saudelegis/anvisa/2009/rdc0044_17_08_2009.html)

## Código de modelo em Climatização

Em **Modelos de equipamento**, selecione fabricante e tipo, informe o nome comercial e, quando disponível, preencha **Código do modelo** com até 64 caracteres. A ficha de cadastro e de edição permite buscar nas listas de fabricantes e tipos. A filial aceita um código por fabricante, inclusive ao consultar os modelos arquivados. O código pode ficar em branco.

Busque por esse código na carteira de modelos ou de equipamentos e no seletor da ficha de equipamento. A leitura de plaquetas pode identificar um modelo ativo pelo nome ou pelo código quando houver uma única correspondência na filial. Se houver duas correspondências, selecione o modelo na ficha. O código de modelo e a série ou patrimônio têm campos próprios.

A ficha em PDF, o PMOC e os documentos de ordem exibem o código quando preenchido. A ordem conserva a ficha de equipamento gravada na abertura. Uma nova emissão de PMOC usa o código vigente. No cadastro e edição via `/climatizacao/api/v1/ativos/modelos-equipamentos`, `modelCode` aceita texto ou uma string vazia para retirar o código. A omissão do campo preserva valores cadastrados. A migração 90 adiciona a coluna opcional e a chave única por fabricante e filial em `climatizacao_modelo_climatizacao`.

## Fabricantes e tipos de equipamento em Climatização

Abra **Modelos, fabricantes e tipos**. Fabricantes aceitam nomes de até 120 caracteres e tipos aceitam até 80. No mesmo formulário usado para criar e editar, marque **Ativo** para disponibilizar o cadastro nas escolhas do modelo. Para desativar um fabricante ou tipo em uso, reclassifique ou arquive os modelos ativos vinculados. O cadastro iniciado dentro de um modelo precisa estar ativo para preencher a seleção no retorno ao rascunho.

Em **Tipos de equipamento**, marque a participação no PMOC para disponibilizar os equipamentos classificados nas próximas seleções e emissões. O Plano de Manutenção do Local continua reunindo todo o parque ativo do local. As emissões já armazenadas conservam o PDF original. Se um equipamento de um rascunho deixar de participar, ajuste a seleção antes da próxima emissão.

Para **Plano de manutenção sugerido**, escolha um plano ativo e compatível, mantenha a sugestão padrão do Tonni ou deixe a seleção para a ficha de equipamento. A sugestão padrão prioriza os planos compatíveis mais específicos. Na prévia do PMOC e no Plano de Manutenção do Local, **Aplicar plano sugerido** aparece para equipamentos sem rotina ativa. Confirme o equipamento, técnico e primeira data. O Tonni revalida a configuração e retorna ao documento após criar as rotinas.

A migração 55 → 56 amplia `modelo_climatizacao.kind` para 80 caracteres e acrescenta as opções a `classificacao_modelo`. O plano sugerido usa chave estrangeira composta pela empresa e filial. Tipos anteriores preservam a participação no PMOC e a sugestão padrão. A API de ativos usa `active` e `typeSettings`; valores omitidos preservam a configuração existente nas edições. O formulário de novo tipo começa com participação no PMOC desmarcada e seleção manual do plano.

## Assinatura do Tonni em Climatização

Na matriz, abra **Administração → Assinatura** ou `/climatizacao/administracao/assinatura`. A área mostra o plano atual, a vigência futura, as ofertas e as faturas da empresa. Para emitir, escolha a oferta, confira o valor e confirme a fatura. Se já houver uma fatura aberta, acompanhe ou cancele essa fatura antes de solicitar outra. Uma troca pode aproveitar o período pago conforme a prévia. A vigência é registrada após a confirmação do recebimento.

Para publicar ofertas e conferir o recebimento, use `dotnet Tonni.Worker.dll --plano-climatizacao`. Configure `TONNI_CLIMATE_PLAN_DATABASE`, `TONNI_CLIMATE_PLAN_INPUT` e `TONNI_CLIMATE_PLAN_OPERATOR` para a conta de faturamento, o JSON de instrução e o operador. A ação `publicar-oferta` recebe `offer` com `code`, `name`, `description`, `features`, `amount`, `published` e `version`. Use versão 0 para nova oferta. `listar-ofertas` mostra as revisões. `listar-faturas` recebe `company`. `confirmar-pagamento` recebe `company`, `invoiceId` e `payment` com `reference`, `amount`, `paidOn` e `version`. A confirmação usa o valor integral e uma referência de pagamento única. `listar-conferencia-pix` e `cancelar-fatura-em-conferencia` atendem os casos que exigem revisão.

Os dados para gerar o Pix ficam em `Tonni:ClimatePlan:Pix`. A conciliação opcional usa `Tonni:ClimatePlan:PixReconciliation`, com `Enabled`, `Environment`, `Database`, `ClientId`, `ClientSecret`, `Certificate` e, quando aplicável, `CertificatePassword`. A conta de conciliação é separada da conta comum do worker. Configure o mesmo chaveiro de Climatização no site e no worker e valide no ambiente bancário de homologação. A migração 78 guarda ofertas e faturas nas tabelas `climatizacao_assinatura_tonni_oferta` e `climatizacao_assinatura_tonni_fatura`. A conta de aplicação consulta ofertas e emite ou cancela faturas. O operador de faturamento publica ofertas e confirma recebimentos.

## Loja de placas de Climatização

Abra **Monitoramento → Loja de placas** ou use o atalho em **Placas**. O catálogo pesquisa por nome ou código, mostra a disponibilidade e abre **Comprar** com o produto selecionado. **Meus pedidos** lista data, produtos, situação, total e rastreio da filial. A consulta exige **Financeiro**. O administrador com **Operações** e gestão financeira cadastra, edita e cancela pedidos pendentes.

Escolha as placas e suas quantidades e informe o endereço de entrega. O preço inclui entrega. A confirmação preserva os valores unitários e reserva as unidades. O formulário de edição permite corrigir o endereço e rever as quantidades antes do pagamento. A atualização confere preços, versão e disponibilidade. O cancelamento de um pedido aguardando pagamento devolve o saldo reservado. A ficha mostra o histórico e o link HTTPS de rastreio quando informado pela equipe.

Configure `Tonni:ClimateHardware:PaymentInstructions` para mostrar as instruções comerciais no pedido pendente. A equipe Tonni publica as ofertas e registra o pagamento, a expedição e a entrega por `dotnet Tonni.Worker.dll --loja-placas-climatizacao`. Use `TONNI_CLIMATE_HARDWARE_DATABASE` com uma credencial de operação separada, `TONNI_CLIMATE_HARDWARE_INPUT` com o arquivo JSON e `TONNI_CLIMATE_HARDWARE_OPERATOR` com a identificação do operador. Restrinja a leitura do JSON de entrada e dos resultados, que podem conter endereços de entrega.

- `listar-ofertas` consulta o catálogo operacional. `publicar-oferta` recebe `offer` com `sku`, `name`, `description`, `amount`, `available`, `published` e `version`. Use versão 0 para criação. `available` é o saldo livre, descontadas as reservas existentes. `historico-oferta` recebe `offerId` e mostra as revisões de publicação.
- `listar-pedidos` aceita `company`, `situation` e `page`. `consultar-pedido` recebe `company`, `branch` e `order` e mostra endereço, itens e histórico. Use esses identificadores e `version` para alterações.
- `confirmar-pagamento` recebe `payment.reference` e `payment.amount`. Confirme o valor integral e use a referência única do recebimento. `registrar-envio` recebe `shipment.carrier`, `shipment.tracking` e, quando disponível, `shipment.trackingUrl`. `registrar-entrega` confirma a entrega após o envio. `cancelar-pedido` libera o estoque antes do pagamento.

As migrações 92 e 93 criam `climatizacao_loja_placa_oferta`, `climatizacao_loja_placa_pedido`, `climatizacao_loja_placa_item`, `climatizacao_loja_placa_evento` e `climatizacao_loja_placa_revisao`. O aplicativo consulta a oferta e atualiza o saldo e a versão. A conta operacional consulta unidade e itens, publica ofertas, inclui revisões e eventos e atualiza os campos de confirmação nos pedidos. Inclua as cinco tabelas no backup de Climatização. Preços e saldos operacionais serão publicados pela Tonni. A validação local simulou a confirmação e o transporte sem chamar provedores externos.

## Conta própria de monitoramento em Climatização

Na filial prestadora, um administrador com **Operações** e gestão de clientes abre **Conta própria** pelo menu ou pela tela **Cobrança de monitoramento**. Em **Criar conta para o cliente**, preenche nome do negócio, pontos previstos, nome e e-mail do titular. Telefone e autorização de contato por WhatsApp são opcionais. A ficha mostra o código curto, o estado e a validade do convite. Em **Pedidos em andamento**, é possível editar na mesma página, renovar o convite por sete dias ou cancelar. Para trocar o endereço de e-mail, cancele a solicitação e abra outra.

O convite pelo e-mail usa `Tonni:PublicOrigin`, o chaveiro de Climatização e a fila de identidade `climatizacao_fila_acesso`. A edição dos pontos sem renovação atualiza a prévia apresentada ao titular no link existente. A ativação registra o titular como administrador da matriz da nova empresa. Se ele já possui conta com o mesmo e-mail, pode entrar para aceitar o convite. Se autorizar a assistência na ativação, o autor da solicitação recebe um vínculo de técnico da matriz, limitado pelas permissões de instalação de placas e sensores. O titular pode desativar o vínculo em **Equipe**. Renovação e cancelamento invalidam o endereço anterior.

O titular encontra as condições comerciais em **Assinatura** e cadastra os pontos na nova empresa. A quantidade prevista orienta a instalação. A cobrança é contratada no portal de assinatura e os ativos da prestadora permanecem na empresa de origem. Para transferir somente a cobrança de pontos existentes, use **Cobrança de monitoramento**. A autorização de WhatsApp fica registrada na ficha e o convite usa o e-mail.

A migração 91 adiciona `climatizacao_conta_propria_clima`. O comando de provisionamento concede à conta da aplicação acesso às solicitações e inserção nas colunas de identificação da empresa de Climatização. A API da carteira usa `/climatizacao/api/v1/conta-propria`, com busca e filtros `em-andamento`, `ativadas` e `historico`. Alteração e cancelamento conferem a versão da solicitação. O aceite e a concessão ficam na auditoria. Os testes locais usam a fila de e-mail com endereços fictícios. O disparo no ambiente publicado depende do SMTP do segmento.

## Cobrança de monitoramento em Climatização

Em **Cobrança de monitoramento**, o administrador da filial com **Operações** e **Financeiro** escolhe cliente, responsável e pontos ativos de Controlador ou Sitrad. O responsável precisa ter acesso completo e ativo ao Espaço do Cliente. O mesmo formulário cria e edita a proposta antes do aceite. A ficha registra código, situação, pontos, valor mensal e faturas emitidas. Um ponto fica disponível para nova proposta depois de retirada, recusa ou encerramento. O prestador continua operando o monitoramento.

Em **Plano do cliente**, o formulário sugere o plano de menor mensalidade entre os que comportam os pontos marcados. O operador pode escolher outro compatível. A confirmação guarda código, nome, limite e valor mensal na proposta, que aparecem também no Espaço do Cliente. Propostas emitidas com tarifa por ponto preservam seu cálculo. Uma revisão pode manter as condições gravadas ou escolher outro plano. O cliente recebe a revisão atual após **Enviar para aprovação**.

Configure a lista `Tonni:ClimateMonitoringBilling:Plans` na web, com `Code`, `Name`, `PointLimit` e `MonthlyAmount` para cada plano. Use códigos únicos de até 40 caracteres com letras minúsculas, números e hífens, e limites de 1 a 100 pontos. Os valores vêm da configuração comercial do Tonni. A configuração `MonthlyPointPrice` continua disponível para propostas por ponto.

Habilite `Tonni:ClimateMonitoringBilling:Notices:EmailEnabled` com `Tonni:Smtp` na web e no worker para avisar o e-mail do responsável. Configure o WhatsApp nos dois serviços em `Tonni:ClimateMonitoringBilling:Notices:Branches:<ID da filial sem hífens>` com `WhatsAppEndpoint` e `WhatsAppToken`. O canal usa um único número do contato ativo daquele cliente e filial, com WhatsApp como canal preferencial e o e-mail do responsável. O worker usa `Tonni:PublicOrigin` para compor o endereço do Espaço do Cliente. Os avisos saem pela fila com retentativas e descartam versões substituídas, recusadas, aceitas ou retiradas. A ficha mostra a situação de cada canal. Enviado indica o aceite do transporte. Homologação nos provedores permanece pendente.

No **Espaço do Cliente**, o responsável designado consulta e aceita, recusa ou encerra a cobrança futura. A primeira fatura pertence ao mês seguinte ao aceite e vence no último dia da competência. A proposta preserva a tarifa por ponto informada no cadastro. O processo em segundo plano verifica a cada cinco minutos se há uma fatura a emitir na competência corrente. Se o cliente, o acesso do pagador ou os pontos vinculados ficarem indisponíveis, a emissão é suspensa. Faturas já emitidas permanecem no histórico.

Configure `Tonni:ClimateMonitoringBilling:MonthlyPointPrice` na aplicação. Configure `PixKeyType`, `PixKey`, `Receiver` e `City` na seção `Tonni:ClimateMonitoringBilling` do worker de Climatização. A chave do recebedor é protegida com o chaveiro do segmento, compartilhado pela aplicação e pelo worker. Guarde o chaveiro junto ao procedimento de recuperação. Use configuração protegida fora do repositório para a chave Pix, a credencial e o certificado.

Para a conciliação Efí, configure `PixReconciliation:Enabled`, `Environment` (`Homologacao` ou `Producao`), `ClientId`, `ClientSecret`, `Certificate` e, se necessário, `CertificatePassword` dentro da mesma seção do worker. A baixa automática valida a referência, a chave, o valor e o prazo do recebimento. Divergências ficam **Em conferência** para acompanhamento operacional. Preço, chave, credenciais e certificado reais dependem de configuração. A homologação bancária permanece pendente.

A migração 56 → 57 acrescenta `climatizacao_assinatura_monitoramento_clima`, `climatizacao_assinatura_monitoramento_ponto_clima` e `climatizacao_assinatura_monitoramento_fatura_clima`. A migração 68 → 69 acrescenta à proposta a cópia das condições do plano e os identificadores dos avisos em `climatizacao_fila`. Inclua essas tabelas no backup de Climatização. A API administrativa usa `/climatizacao/api/v1/transferencia-cobranca`. `GET /opcoes?cliente={id}` inclui os planos em ordem crescente de mensalidade. A gravação por `POST` ou `PUT` aceita `planCode` e `planAmount` para conferir o valor observado.

## Contas e caixa em Climatização

Em **Contas e caixa**, o administrador com Financeiro cria, edita, arquiva e restaura contas da filial. O formulário oferece nome único, tipo e saldo inicial opcional com a data de referência. Use o saldo antes das baixas da data informada. O saldo inicial e a data ficam fixos após a primeira movimentação. Com Financeiro, a equipe autorizada consulta a lista, o extrato e a exportação.

Na ficha de um lançamento, selecione uma conta ativa da filial ao registrar a baixa. A opção **Nova conta** abre o formulário completo e depois volta ao lançamento com a conta selecionada. Recebimentos e mensalidades aumentam o saldo. Despesas reduzem o saldo. O estorno lança o valor inverso na conta original, inclusive se ela estiver arquivada, e preserva os dois movimentos. A ficha e o comprovante mostram a conta.

O extrato usa a data da baixa para apresentar saldo anterior, saldo inicial aplicado dentro do recorte, entradas, saídas e saldo final. O CSV usa os mesmos filtros. Use o extrato para conferir as movimentações registradas com a fonte externa. A seção **Baixas sem conta informada** reúne movimentos anteriores à migração e baixas feitas por clientes antigos da API que omitem `accountId`. Ela conserva a origem financeira indeterminada desses valores.

A migração 57 → 58 cria `climatizacao_caixa_conta_clima` e adiciona `cash_account_id`, índice de período e chave estrangeira composta em `climatizacao_baixa_clima`. Inclua a tabela nova no backup de Climatização. A API administrativa fica em `/climatizacao/api/v1/financeiro/contas`. O nome da conta e o saldo inicial são dados operacionais da filial.

## Categorias financeiras de Climatização

Em **Categorias financeiras**, use **Adicionar receita** ou **Adicionar despesa**. O administrador com Financeiro define o nome e pode editar, arquivar e restaurar a categoria. O nome é único dentro do tipo na filial. O tipo escolhido fica fixo depois do cadastro. Usuários com Financeiro podem consultar as categorias e os lançamentos vinculados.

Selecione uma categoria ativa do mesmo tipo no formulário de lançamento avulso ou recorrência. Um lançamento conserva o nome gravado. A recorrência também conserva sua categoria e repassa o vínculo e o nome gravado aos próximos lançamentos. Pendências já programadas continuam após o arquivamento. Ao editar um registro anterior, o formulário oferece a opção de manter sua categoria, mesmo arquivada. A seleção permanece disponível no filtro dos lançamentos e na exportação em CSV, pelo identificador da categoria.

Os registros anteriores sem vínculo mantêm os textos gravados. A API de recorrências continua recebendo `category` como texto para registros sem vínculo. Para apontar para o cadastro, envie `categoryId`. Em uma edição, omitir `categoryId` conserva o vínculo existente de mesmo tipo. Para limpar a categoria, use **Sem categoria** na tela ou `00000000-0000-0000-0000-000000000000` em `categoryId` pela API. O filtro de lançamentos usa `?categoria={id}`.

A migração 58 → 59 acrescenta `climatizacao_categoria_financeira_clima` e vincula lançamentos e recorrências por empresa, filial e tipo. Inclua a tabela nova no backup de Climatização. A API do cadastro fica em `/climatizacao/api/v1/financeiro/categorias`.

## Fornecedores de Climatização

Em **Fornecedores**, filtre por **Todos**, **Ativos** ou **Inativos** e busque por nome, CPF, CNPJ ou telefone. Cadastro e edição usam a mesma página. Informe nome ou razão social. Documento e telefone são opcionais. A seleção em lote opera nos fornecedores marcados na página e confere as versões de todos antes de arquivar ou restaurar. Alterações exigem perfil de administrador com Financeiro.

A ficha abre **Nova despesa** com o fornecedor selecionado. Uma despesa avulsa pode ter fornecedor e ficar sem cliente. Para lançamentos vinculados a contrato ou ordem, informe o cliente correspondente. A recorrência de despesa pode usar o mesmo fornecedor e repassa o nome gravado aos lançamentos gerados. Um fornecedor inativo sai dos novos cadastros. Os lançamentos e as recorrências anteriores preservam o vínculo e o nome gravado.

O **Total pago** soma as baixas das despesas e desconta os estornos. O saldo em aberto considera as despesas ainda válidas. A conta escolhida na baixa continua exibindo o movimento e a reversão. Abra **Ver despesas do fornecedor** para aplicar o mesmo filtro à carteira e ao CSV. Na API financeira, use `supplierId` para selecionar e `?fornecedor={id}` para filtrar. Em uma edição, omitir `supplierId` em uma despesa conserva o vínculo. Para remover, use **Sem fornecedor** ou `00000000-0000-0000-0000-000000000000` na API.

A migração 59 → 60 cria `climatizacao_fornecedor_clima` e vincula despesas e recorrências por empresa e filial. A API do cadastro fica em `/climatizacao/api/v1/financeiro/fornecedores`. Inclua a tabela de fornecedores no backup de Climatização.

## Centros de custo de Climatização

Em **Centros de custo**, o administrador com Financeiro cria o cadastro com nome único na filial e pode editar, arquivar ou restaurar. O mesmo formulário é usado na criação e na edição. Nos lançamentos e nas recorrências, o campo aparece quando há centros ativos ou uma classificação já gravada. A carteira e o CSV financeiro podem filtrar pelo centro. Os custos operacionais usam o mesmo cadastro e conservam os textos dos registros anteriores.

Na ficha de uma cobrança automática, use **Classificar centro de custo** enquanto o lançamento estiver ativo e antes da primeira baixa. O repasse de comissão assume o centro da cobrança de origem quando existe classificação. A recorrência conserva e repassa o vínculo e o nome gravado aos lançamentos que gera. O arquivamento retira o centro das novas escolhas e preserva os vínculos anteriores.

Em **Resultado do período**, selecione as datas e, se quiser, um centro. Os valores usam a data da baixa, com o estorno reconhecido na data em que ocorreu. As receitas e despesas são apresentadas líquidas das respectivas reversões no período. A lista detalhada e o CSV mostram o nome registrado, o lançamento e o efeito no caixa. A linha **Sem centro de custo** reúne baixas sem classificação. Custos operacionais são registrados na carteira de custos. Um repasse pago aparece no resultado pela sua baixa financeira.

A API do cadastro e do resultado fica em `/climatizacao/api/v1/financeiro/centros-custo`. Nos lançamentos e nas recorrências, `costCenterId` seleciona o centro. Omitir o campo na edição preserva o vínculo. Para remover, use **Sem centro de custo** ou `00000000-0000-0000-0000-000000000000` na API. A migração 60 → 61 cria `climatizacao_centro_custo_clima` e adiciona os vínculos por empresa e filial, além do índice das baixas por período. Inclua a tabela no backup do produto.

### Minha empresa em Climatização

Em **Dados**, cadastre o telefone comercial, o e-mail e o endereço da prestadora. O cadastro da matriz vale nas filiais da mesma empresa. O endereço de atendimento do cliente permanece na ficha do local e aparece com seu próprio rótulo no PMOC. Deixe os campos comerciais em branco para retirar essa identificação das próximas emissões.

Confira a prestadora na prévia do PMOC ou do plano do local. Uma alteração de identificação pede nova prévia antes da emissão. Os PDFs já guardados permanecem disponíveis pelo histórico. Orçamentos apresentados registram a identificação usada naquele momento. Os rascunhos usam a configuração atual.

A API `PUT /climatizacao/api/v1/configuracoes/empresa/dados` aceita o objeto opcional `provider` e a versão da empresa. O envio sem o objeto mantém o cadastro comercial existente. O objeto vazio retira o cadastro. A versão 89 adiciona `provider_details` a `climatizacao_perfil_documental_clima`. Execute `--migrate` para Climatização e aplique as permissões de leitura do worker com `--mysql-prepare`, conforme o provisionamento do projeto. Inclua a tabela de perfil e os PDFs emitidos no backup do segmento.

Acesse **Minha empresa** no menu administrativo ou em `/climatizacao/configuracoes/empresa`. O administrador com vínculo ativo na matriz pode alterar razão social, documento, nome em exibição, cor, logotipo, contato nos documentos e responsável técnico. Marca reutiliza a aparência do segmento. Aceita PNG ou JPG de até 2 MB, verifica o conteúdo e armazena uma imagem PNG. A prévia mostra a marca com o nome e o contato. A aba Fiscal encaminha aos cadastros da filial selecionada conforme as permissões Financeiro e Operações.

O nome e o registro profissional são sugeridos ao criar um PMOC. A referência de responsabilidade técnica deve ser preenchida no plano. A marca aparece nos PDFs de OS e visita, relatórios de indicadores e conformidade, manutenção do local, orçamento, PMOC e ficha de equipamento. Os PDFs emitidos e armazenados permanecem disponíveis com a marca da emissão. Se a marca mudar entre a prévia e a confirmação do PMOC ou do plano do local, confira uma nova prévia.

A API em `/climatizacao/api/v1/configuracoes/empresa` devolve a ficha e suas versões. Atualize `/dados`, `/marca` ou `/responsavel-tecnico` com PUT. O upload usa PUT multipart em `/marca/logotipo` e recebe o arquivo em `arquivo`. A inclusão recebe nome, cor, contato e as duas versões na consulta. A remoção usa DELETE com `versaoAparencia` e `versao`. A sugestão técnica está em `/climatizacao/api/v1/pmoc/responsavel-padrao`. A migração 61 → 62 cria `climatizacao_perfil_documental_clima`, tabela vinculada à empresa e incluída no backup das tabelas do segmento.

### Notas fiscais emitidas em Climatização

Acesse **Fiscal → Notas fiscais** em `/climatizacao/fiscal/notas` ou use o atalho na aba Fiscal de **Minha empresa**. A carteira mostra as NFS-e autorizadas em Produção Restrita para a filial selecionada. Busque pelo número da nota, chave de acesso, cliente ou código do documento. O período filtra a data de emissão no fuso de Brasília. A ficha preserva a busca e o período ao voltar. **Baixar XML** entrega o arquivo autorizado armazenado no Tonni e registra a exportação. Lista, ficha e download exigem administrador com Financeiro e Operações na filial.

O número, a data de emissão e o valor líquido são lidos dos campos `nNFSe`, `dhProc` e `vLiq` do XML da NFS-e. A carteira marca como indisponível cada campo ausente no XML armazenado. A tela de preparação em `/climatizacao/fiscal` exibe a situação do rascunho e a situação do envio à SEFIN em colunas próprias. [Especificações técnicas da NFS-e](https://www.gov.br/nfse/pt-br/biblioteca/documentacao-tecnica/rtc/nt-008-se-cgnfse-danfse-20260505.pdf#page=16)

A API `GET /climatizacao/api/v1/fiscal/notas` usa `q`, `inicio`, `fim` e `p`. A migração 62 → 63 preenche as três colunas em `climatizacao_nfse_envio` a partir dos XMLs autorizados já armazenados e preserva os bytes dos arquivos, o status e os horários de processamento. Execute `--mysql-prepare` e inicie a web e o worker de Climatização da mesma versão. Para homologação externa, use a configuração fiscal e o certificado autorizado da filial.

### Coletor Sitrad de Climatização

1. No Sitrad Pro, habilite a API e use um usuário autorizado para leitura do instrumento. Na filial do Tonni, acesse **Monitoramento → Conexões Sitrad**. Cadastre a URL HTTPS da API, o usuário e a senha. Se o servidor usa certificado privado, confira a impressão SHA-256 por um canal confiável e informe os 64 dígitos no cadastro. O coletor confere também o nome do servidor e a validade do certificado.
2. Cadastre o sensor com origem **Sitrad** e vincule-o à conexão. Informe o identificador do instrumento e o código do canal conforme a API da instalação. A conexão pode atender todos os clientes autorizados da filial ou ficar restrita a um deles. O cadastro do ponto mantém o vínculo com o sensor e com as regras de alarme.
3. Abra a conexão e emita a credencial do coletor. Transfira o identificador e a chave para o cofre da instalação. Defina `TONNI_SITRAD_CONEXAO` com o identificador, `TONNI_SITRAD_CHAVE` com o segredo emitido, `TONNI_SITRAD_TONNI_URL` com a URL HTTPS que termina em `/climatizacao/` e `TONNI_SITRAD_FONTE` com a URL HTTPS autorizada que termina em `/api/v1/`. Execute `dotnet run --project tools/Tonni.SitradCollector -- --once` na rede do servidor Sitrad e confira o resultado na ficha do sensor. Para coleta contínua, execute sem `--once` sob o supervisor da instalação.
4. A cada ciclo, o coletor baixa a configuração pelo canal autenticado e respeita o intervalo de cada sensor, inicialmente de cinco minutos. Usa a última medida válida do canal, converte °C e °F quando necessário e envia a mesma operação se precisar repetir a mesma medida. O Tonni registra o horário da medição, aplica a calibração e avalia os alarmes. Ao substituir a senha, o servidor, o usuário, o certificado ou o cliente da conexão, emita uma nova chave. Você também pode revogar a chave na ficha.

O servidor Tonni mantém a senha com ASP.NET Data Protection, associada à empresa, à filial e à conexão. A interface administrativa exibe a chave do coletor uma vez e guarda apenas seu hash. A API administrativa está em `/climatizacao/api/v1/integracoes/sitrad`. A configuração e as leituras do coletor usam `/climatizacao/api/v1/sitrad/coletor/{id}`, TLS e a chave da conexão. A autorização do administrador que emitiu a chave é conferida a cada requisição. Preserve o diretório de chaves de proteção no backup do segmento.

A migração 63 → 64 adiciona `climatizacao_conexao_sitrad_clima` e `climatizacao_ponto_sitrad_clima` ao `tonni_core`. Aplique `--mysql-prepare` e inclua as tabelas no backup de Climatização. Para homologar a instalação real, confira a versão do Sitrad, a habilitação da API, o certificado e os canais do piloto. [Documentação da API do Sitrad](https://gitlab.com/full-gauge/sitrad/api-docs)

### Modelos de acesso e convites de Climatização

A aba **Vínculos**, em **Equipe e convites**, mostra nome, e-mail, perfil, unidade, último login e situação. Os totais de ativos e inativos respeitam a busca, a unidade e o perfil selecionados. O último login vem de uma autenticação concluída em Climatização e aparece no horário de Brasília. A lista indica **Sem login registrado** quando a auditoria disponível não contém um acesso concluído. O administrador pode abrir a ficha para revisar as permissões ou a situação do vínculo.

Em **Perfis de acesso**, a descrição e a quantidade de vínculos ativos da unidade aparecem ao lado de cada modelo. **Administrador** e **Técnico** são os dois perfis de negócio. Um convite aceito ou a seleção de um modelo na edição grava a revisão aplicada. Revisar o modelo afeta as próximas concessões. Desativar um vínculo tira a pessoa da contagem e preserva a origem para reativação. Uma alteração manual de perfil ou de permissões desvincula o modelo. Os vínculos de outra unidade aparecem nos respectivos recortes. Os totais por modelo contam os vínculos ativos da própria unidade do modelo.

A migração 94 registra em `climatizacao_vinculo` a origem do modelo e a revisão aplicada. A migração recupera associações de convites antigos quando o aceite foi auditado, as permissões conferem e não há alteração posterior do vínculo. Os vínculos com origem incerta conservam suas permissões. As consultas de último login usam leitura limitada a conta, ação, resultado e data em `climatizacao_auditoria_acesso`.

A API `GET /climatizacao/api/v1/equipe/usuarios` aceita `unidade`, `q`, `perfil`, `ativo`, `page` e `size`. Os tamanhos são 10, 25, 30, 50 e 100. O retorno inclui os totais e os registros da página com o último login e o modelo aplicado, quando identificados.

Em **Perfis de acesso**, selecione uma unidade administrada e abra **Novo modelo de acesso**. Use o mesmo formulário para editar nome, descrição, situação e permissões. A unidade do modelo permanece fixa. A ficha mostra o código e a revisão. Selecione um perfil de negócio, **Administrador** ou **Técnico**, e escolha as áreas **Clientes**, **Relatórios**, **Operações**, **Chamados** e **Financeiro**. As regras de atribuição de ordens e de administração continuam a ser verificadas a cada ação.

Em **Cadastro de clientes**, escolha **Consulta e gestão de clientes**, **Somente consultar clientes** ou **Sem acesso ao cadastro de clientes**. Marque também a permissão **Clientes** para conceder consulta ou gestão. A consulta permite abrir a carteira, fichas, contatos e endereços da filial. A gestão permite cadastrar, editar, arquivar, restaurar e vincular clientes na importação. A administração de acessos ao Espaço do Cliente exige gestão, perfil **Administrador** e **Operações**. Em ordens autorizadas, a seleção de clientes ativos da filial continua disponível por nome. Na API, use `clima-clientes-consulta` ou `clima-clientes-bloqueado`. Omitir o nível ou usar `clima-clientes-padrao` mantém a regra dos vínculos anteriores.

Em **Orçamentos**, escolha **Gestão de orçamentos para administradores**, **Somente consultar orçamentos** ou **Sem acesso aos orçamentos**. A consulta exige **Operações** e **Financeiro** e permite abrir a lista, a ficha, o histórico e o PDF na filial. O nível de consulta pode ser concedido ao Técnico. A gestão exige perfil **Administrador** e libera cadastro, edição, decisões, conversão, compartilhamento e configuração do Pix e da maquininha. Para gerar uma ordem a partir do orçamento, libere também **Criar ordens** e, se houver técnico responsável, **Atribuir técnico**. A regra se aplica ao aceite automático e à conversão manual. Os links emitidos continuam sujeitos à validade e à situação do orçamento. Na API, use `clima-orcamentos-consulta` ou `clima-orcamentos-bloqueado`. Omitir o nível ou usar `clima-orcamentos-padrao` mantém a gestão vinculada às permissões anteriores.

Em **Estoque**, **Acesso conforme o perfil** mantém a gestão para Administradores e a consulta e o consumo nas ordens atribuídas aos Técnicos. **Somente consultar estoque** abre saldos, fichas e movimentos. **Consultar e dar baixa no estoque** permite também saídas avulsas, baixa no estoque de clientes e consumo em ordens autorizadas. Cadastros, entradas, ajustes, devoluções e arquivamento exigem o nível de gestão. **Sem acesso ao estoque** oculta o catálogo e os saldos. Uma ordem ainda pode registrar pendências de peças informadas manualmente. A baixa exige autorização também na sincronização do modo de campo e na decisão de uma aprovação. Na API, use `clima-estoque-padrao`, `clima-estoque-consulta`, `clima-estoque-baixa` ou `clima-estoque-bloqueado`. As opções exigem **Operações**.

Em **IoT, dispositivos e alertas**, **Seguir o perfil de Operações** conserva o acesso anterior. Em **Usar permissões por ação**, libere a consulta em cada grupo a que o vínculo precisa ter acesso. Módulos abrangem placas e conexões Sitrad. Pareamento permite cadastrar, vincular pontos e emitir credenciais. Configuração permite editar a conexão, a placa e os pontos. A consulta mostra o estado do coletor. Endereço, usuário e configuração do certificado Sitrad exigem gestão da conexão. Sensores têm autorização própria para consulta de leituras, cadastro, configuração e leituras locais. O acesso para desativar dispositivos cobre a situação das placas, sensores e conexões, além da revogação de credenciais. Placas e conexões desativadas precisam de nova credencial após reativação. Alertas têm consulta e gestão independentes. Gerar a ordem exige também **Criar ordens** e **Atribuir técnico**. A entrada de telemetria segue a credencial e o escopo do coletor.

Na API, use `clima-iot-personalizado` com os códigos `clima-iot-modulos-visualizar`, `clima-iot-modulos-parear`, `clima-iot-modulos-configurar`, `clima-iot-dispositivos-visualizar`, `clima-iot-dispositivos-configurar`, `clima-iot-dispositivos-descomissionar`, `clima-iot-alertas-visualizar` e `clima-iot-alertas-gerenciar`. Omitir o modo ou enviar `clima-iot-padrao` mantém o acesso anterior. A situação de um registro pode ser atualizada com POST em `/api/v1/sensores/{id}/situacao`, `/api/v1/placas/{id}/situacao` e `/api/v1/integracoes/sitrad/{id}/situacao`, sob `/climatizacao`, com `active` e `version`.

Em **Ativos**, escolha **Consulta e gestão de ativos**, **Somente consultar ativos** ou **Sem acesso ao cadastro de ativos**. A consulta abre listas, fichas, PDFs, etiquetas e históricos de importação na filial. A gestão também libera cadastro, edição, arquivamento, restauração, importação e leitura de plaqueta. Ambos os níveis exigem a permissão **Operações**. O bloqueio do catálogo conserva o uso de referências a equipamentos nos fluxos de serviço autorizados. O mesmo seletor aparece nos perfis, nos convites e na edição de um vínculo.

Na API, inclua `clima-ativos-consulta` ou `clima-ativos-bloqueado` em `permissions`. Omitir esses códigos ou usar `clima-ativos-padrao` mantém a gestão vinculada a **Operações**. Selecione somente um nível. Os modelos e vínculos anteriores continuam sujeitos às permissões já cadastradas.

Em **Ordens de serviço**, escolha **Seguir a permissão Operações** para preservar o acesso anterior ou **Usar permissões por ação**. Nesse segundo modo, **Visualizar ordens** libera a lista, a ficha e o quadro. No modo padrão da agenda, também libera a consulta aos agendamentos. **Criar ordens** libera a abertura. **Editar e executar ordens** também libera alterações, etapas e sincronização de campo. **Arquivar e restaurar** e **Atribuir técnico** exigem o perfil **Administrador**. Visualizar é a base para as demais ações. Técnicos continuam limitados às ordens atribuídas a eles.

A ficha oferece **Atribuir técnico** a quem tem essa ação. A troca registrada pela ficha ou pela API preserva cliente, assunto e prazo. Para ordens vinculadas a uma visita ativa, ajuste o responsável na agenda com as permissões da operação. Uma abertura que também agenda, atribui ou registra um atendimento realizado exige as permissões dessas ações.

Na API de modelos, inclua `clima-ordens-personalizado` em `permissions` para usar as ações `clima-ordens-visualizar`, `clima-ordens-criar`, `clima-ordens-editar`, `clima-ordens-arquivar` e `clima-ordens-atribuir`. Omitir o modo ou usar `clima-ordens-padrao` mantém a regra anterior. Envie `technician` e `version` a `PUT /climatizacao/api/v1/ordens/{id}/atribuicao`. Use `technician: null` para remover a atribuição. A API revalida as permissões a cada sincronização de campo.

Em **Agenda e aprovação de execuções**, **Agenda técnica** oferece **Seguir permissões de ordens**, **Consultar e gerenciar agenda**, **Somente consultar agenda** e **Sem acesso à agenda**. O técnico consulta as visitas atribuídas a ele. A consulta à agenda pode ser concedida sem acesso à ficha da ordem. A gestão exige perfil **Administrador** e as ações de ordens que o agendamento envolve. Cadastros, remarcações e cancelamentos passam por essas verificações também pela API.

Em **Execuções do PMOC**, use **Seguir permissão de editar ordens**, **Permitir aprovação de execuções do PMOC** ou **Bloquear aprovação de execuções do PMOC**. A decisão exige perfil **Administrador** com acesso à ordem e segue as regras de aprovação da filial ou matriz. O nível dedicado vale para solicitações da etapa de execução em ordens elegíveis ao relatório do PMOC. A aprovação registra o responsável que aparece em **Aprovado por**. Outras aprovações usam as permissões da ordem.

Em **Movimentações e cadastros financeiros**, **Somente consultar movimentações** exige também **Financeiro**. O nível libera a consulta de lançamentos, custos e cadastros financeiros. A gestão de títulos, baixas, estornos, fechamento, recorrências e cadastros exige o nível padrão com perfil Administrador. O usuário em consulta pode consultar a cobrança da ordem, e o registro da etapa de recebimento exige acesso de movimentação. Orçamentos têm níveis próprios.

No contrato de manutenção, o acesso de consulta permite editar os dados operacionais e abrir os termos e os comprovantes de assinatura. Os valores, o vencimento e a geração automática aparecem para consulta. Nos contratos com cobrança, a gestão financeira também controla a alteração da vigência, renovação, arquivamento e restauração. Gerar mensalidade, converter um orçamento em contrato com valor e criar ou revogar convites de assinatura exigem gestão financeira.

Na **Cobrança de monitoramento**, Operações e Financeiro liberam a carteira, as fichas e as faturas da filial. O administrador com gestão financeira pode criar e editar propostas, retirá-las ou encerrar as cobranças futuras. Cadastro e edição usam o mesmo formulário em página inteira.

Em **Fiscal**, mantenha o acesso padrão ou escolha **Usar permissões por ação**. Libere **Operações**, **Financeiro** e **Visualizar notas e configuração fiscal** para consultar documentos, parâmetros e arquivos da filial. Para gravar emitente, serviço, tributação e numeração, conceda **Configurar a emissão fiscal**. Para preparar, simular, colocar na fila e gerenciar notas, conceda **Emitir e gerenciar notas**. As duas últimas ações exigem perfil Administrador. A fila fiscal revalida o acesso do responsável antes de processar. O certificado e o esquema XML da homologação são configurados no servidor.

Em **Assinatura do Tonni**, use **Gestão pelo administrador da matriz**, **Somente consultar assinatura** ou **Sem acesso à assinatura**. A consulta exige Financeiro no vínculo da matriz. A gestão exige também perfil Administrador com gestão financeira. O perfil em consulta vê ofertas e faturas, inclusive pagamentos já confirmados. A emissão, o Pix da fatura e os cancelamentos exigem gestão.

Para a API de perfis, o grupo financeiro usa `clima-financeiro-padrao` ou `clima-financeiro-consulta`. Fiscal usa `clima-fiscal-padrao` ou `clima-fiscal-personalizado`, com `clima-fiscal-visualizar` e, conforme o perfil, `clima-fiscal-configurar` e `clima-fiscal-emitir`. Assinatura usa `clima-assinatura-padrao`, `clima-assinatura-consulta` ou `clima-assinatura-bloqueada`. Omitir esses códigos na criação do modelo aplica o comportamento padrão da filial.

Na API de perfis, `permissions` aceita um nível de cada grupo. Para agenda, use `clima-agenda-padrao`, `clima-agenda-gerenciar`, `clima-agenda-consulta` ou `clima-agenda-bloqueada`. Para aprovação, use `clima-pmoc-aprovacao-padrao`, `clima-pmoc-aprovar` ou `clima-pmoc-aprovacao-bloqueada`. Quando o código do grupo for omitido, aplica-se o nível padrão.

Em **Usuários e papéis**, **Seguir o perfil do vínculo** mantém a gestão administrativa padrão. Em **Usar permissões por ação**, **Visualizar usuários e perfis** libera consulta à equipe, aos convites, aos vínculos e aos perfis autorizados. As ações de gestão exigem Administrador. **Convidar, editar e inativar usuários** permite gerir vínculos de Técnico. Selecione um modelo aprovado ou use as permissões padrão de Técnico ao convidar. Para manter as permissões atuais ao editar, deixe o modelo em branco. **Criar e editar papéis e permissões** libera a edição de modelos e padrões da filial. A gestão de vínculos de Administrador e a alteração direta de permissões dos vínculos exigem as duas ações de gestão.

Na API, a opção padrão é `clima-equipe-padrao`. Para personalizar, use `clima-equipe-personalizada` e conceda `clima-equipe-visualizar` antes de adicionar `clima-equipe-gerenciar` ou `clima-equipe-papeis`.

Em **Configurações da empresa**, escolha **Conforme o perfil**, **Somente consultar configurações** ou **Sem acesso às configurações**. A consulta abre as versões do fluxo, as etapas, os campos, as regras de aprovação, os modelos, os documentos por etapa, a aparência e **Minha empresa** de acordo com o vínculo. A edição e a publicação exigem Administrador. As telas de configuração da empresa exigem também um vínculo autorizado na matriz. A troca de filial mantém as restrições que a matriz aplica às configurações compartilhadas. Os parâmetros fiscais e de pagamento seguem as permissões de Fiscal e Orçamentos.

Na API de perfis, use `clima-configuracoes-consulta` ou `clima-configuracoes-bloqueadas`. Omitir o grupo ou selecionar `clima-configuracoes-padrao` conserva o padrão do perfil. A opção aparece nos modelos, nos convites e na edição do vínculo.

Em **Equipe e convites → Convidar usuário**, informe nome completo, e-mail e unidades. O modelo deve pertencer a uma das unidades selecionadas. Use **Carregar perfil da unidade** para conferir a revisão. No envio, a revisão define o perfil e as permissões para todas as unidades daquele convite. O aceite usa a revisão registrada no envio. A edição e a inativação do modelo passam a valer nas próximas aplicações. O histórico registra a revisão e a auditoria identifica quem criou, editou ou aplicou o modelo.

Para um vínculo existente, abra **Gerenciar acesso → Editar vínculo** e use um modelo ativo da própria unidade. A mudança vale para o vínculo editado. A API lista os modelos por `unidade`, `q`, `ativo` e `p` em `GET /climatizacao/api/v1/perfis/modelos`. Use POST para criar e GET ou PUT em `/{id}` para consultar ou editar. Os serviços de convite e de vínculo recebem, opcionalmente, `model` com `id` e `version`. Revisões desatualizadas retornam HTTP 409.

A migração 64 → 65 adiciona `climatizacao_modelo_acesso_clima` e `climatizacao_convite_modelo_acesso_clima` ao `tonni_core`. Execute `--mysql-prepare`, atualize a aplicação e inclua as duas tabelas nos backups do segmento. Os convites anteriores continuam disponíveis na equipe.

### Auditoria de Climatização

Em **Auditoria** nos modelos, convites e vínculos, selecione **Conforme o perfil**, **Consultar auditoria** ou **Sem acesso à auditoria**. Conforme o perfil mantém a consulta administrativa na filial em uso. A consulta explícita libera o histórico da filial para Administrador ou os próprios eventos para Técnico. No histórico do Técnico, o evento mostra data, autor, ação e resultado. Referências a ordens exigem atribuição e permissão de consulta. Use `clima-auditoria-padrao`, `clima-auditoria-consulta` ou `clima-auditoria-bloqueada` em `permissions`.

Em `/climatizacao/auditoria`, o período segue o fuso de São Paulo. A consulta mostra autor, tipo, item, mudanças e resultado. O filtro por cliente exige a permissão **Clientes** e aceita os vínculos da filial, inclusive arquivados. Os eventos históricos aparecem nesse recorte quando o item registrado permite chegar ao cliente pelos vínculos existentes, como em fichas, contatos, endereços, ordens, locais, ambientes, equipamentos, orçamentos, oportunidades, contratos e PMOC. Para registros financeiros vinculados, a associação exige também a permissão **Financeiro**.

Nas novas edições de ficha, a auditoria registra os nomes dos campos alterados. Os valores de CPF, CNPJ e os contatos digitados ficam na ficha conforme sua permissão. O CSV exporta até 10.000 eventos com as mesmas permissões e filtros da lista. Cada consulta ou exportação registra data, autor, filial e quantidade apresentada. `GET /climatizacao/api/v1/auditoria` recebe `inicio`, `fim`, `tipo`, `resultado`, `cliente`, `p` e `tamanho` e devolve o período, o total e a página. O fluxo usa as tabelas existentes do `tonni_core`.

### Telas fixadas no menu de Climatização

Abra uma tela indicada no menu e use **Fixar no topo do menu**. Em **Mapa de telas**, procure o grupo **Atalhos de Climatização** para abrir cadastro de clientes, comissões, lançamentos, recorrências, transferência de cobrança, cadastro de peça e baixa. A seção **Telas fixadas** aparece abaixo da unidade selecionada, com os atalhos mais recentes no topo. Use **Desafixar do menu** na tela ou **Desafixar** no mapa. Com JavaScript habilitado, essas ações mantêm na tela os campos já preenchidos.

A preferência é da conta de Climatização. O menu exibe os atalhos autorizados na filial em uso. A baixa iniciada pelo menu pede a seleção de um cliente ativo com itens ativos no estoque da filial. O atalho gravado abre essa seleção sem guardar o cliente escolhido. Se o vínculo perder acesso a uma tela, o atalho fica oculto até que a conta volte a ter autorização. A API usa GET e PUT em `/climatizacao/api/v1/menu/fixadas`. Envie `path`, `pinned` e `version` no PUT. Uma alteração concorrente retorna HTTP 409 quando a revisão está desatualizada.

A migração 78 → 79 acrescenta a coluna JSON opcional `climate_pinned_screens` a `climatizacao_preferencia_usuario`. Execute `--migrate` para Climatização antes de atualizar a aplicação. Inclua a tabela de preferências no backup do segmento.

### Preenchimento da ficha de clientes de Climatização

A coluna **Nome** da carteira mostra o total preenchido e a ficha identifica os itens faltantes. O Tonni conta sete itens opcionais da ficha. O CPF ou CNPJ vem da ficha única do cliente na empresa. Telefone e e-mail podem vir da ficha ou dos contatos ativos da filial. Para CEP, logradouro, número e cidade com UF, a contagem usa o endereço detalhado ativo mais preenchido. Em caso de empate, usa o primeiro por nome e identificador. A lista e a ficha recalculam o indicador após edição ou arquivamento, e a permissão de Clientes vale para a tela e as consultas em `/climatizacao/api/v1/clientes/carteira` e `/climatizacao/api/v1/clientes/{id}`. A contagem usa os dados existentes do `tonni_core`.

### Cadastro inicial de clientes de Climatização

Em **Clientes → Cadastrar cliente**, escolha **Pessoa física** ou **Pessoa jurídica**. Informe nome e, quando disponível, CPF ou CNPJ compatível com a escolha. O telefone e o e-mail são da filial. O tipo é da ficha única na empresa. As fichas anteriores sem tipo informado usam o documento disponível. O endereço detalhado é opcional e aceita CEP, logradouro, número, complemento, bairro, cidade e UF. A ficha usa o endereço de referência digitado. Quando ele está em branco, usa o resumo do endereço detalhado.

Com **Operações**, defina o nome do local inicial ou aceite o nome do cliente. É possível cadastrar até dez linhas e trinta equipamentos. Selecione um modelo ativo da filial ou informe fabricante e tipo. O nome de um modelo novo pode ficar em branco. O formulário aceita capacidade em BTU/h ou faixa de temperatura. Equipamentos da mesma linha recebem patrimônios automáticos quando a série fica em branco. Ambientes com o mesmo nome são reaproveitados dentro do local. Em branco, o ambiente recebe o nome **Geral**.

Use **Conferir cadastro** para revisar o local, os ambientes e as quantidades. Volte aos dados para corrigir qualquer item. **Salvar** grava o cliente e os registros vinculados juntos. A conferência vale por 30 minutos. Alterações nos dados ou nas referências revisadas exigem nova conferência. Se o envio confirmado for repetido, a aplicação devolve os vínculos já criados. Com a permissão **Clientes**, é possível salvar apenas a ficha e o endereço. Se o cadastro partir do PMOC, o local inicial fica selecionado no retorno quando foi criado.

A API usa `POST /climatizacao/api/v1/clientes/cadastro-inicial/previa` para receber os dados e gerar a confirmação. `POST /climatizacao/api/v1/clientes/cadastro-inicial` recebe `input` e `confirmation`. A resposta fornece o cliente, o local e a quantidade de equipamentos cadastrados. A migração 69 → 70 acrescenta complemento ao endereço da filial e permite guardar equipamentos com faixa de temperatura e sem valor em BTU/h.

### Cenários e diagnóstico de OS automática em Climatização

Abra **OS automática** pelo menu, pela carteira de **Alarmes** ou por **Minha empresa → Atendimento**. Com acesso à gestão de configurações da matriz, alarmes e ordens, é possível ajustar o estado geral, os cenários que abrem OS e a inclusão de diagnóstico. A regra de cada sensor mantém sua situação, a opção de abrir ordem e o responsável. A ficha do cliente pode definir sua própria preferência de abertura.

Em **Sensores e conexões → Regras de alarme**, use o mesmo formulário para cadastrar ou editar. Escolha o cenário:

- **Fora da faixa** usa os dois limites e o tempo configurado no sensor. Zero permite registrar na primeira leitura fora da faixa.
- **Não atingiu a temperatura** usa a temperatura de ajuste do sensor e a tolerância informada. Exige que a leitura permaneça acima da meta pelo tempo configurado durante uma sequência de medições.
- **Religou sem atingir a temperatura** conta o prazo a partir de duas leituras consecutivas com o equipamento primeiro desligado e depois ligado. A sequência exige estado explícito. Atingir a meta encerra a verificação do ciclo. Uma interrupção da telemetria ou um estado desconhecido exige nova transição confirmada.
- **Tendência de aquecimento** exige pelo menos três leituras consecutivas em elevação dentro da janela e aumento acumulado igual ou superior ao mínimo.
- **Controlador sem sinal** usa a última medição atual. Para um sensor ligado a uma placa ou ao Sitrad, a verificação exige que essa fonte continue respondendo. Um controlador direto pode ser monitorado após sua primeira leitura válida. Uma medição atual encerra a ocorrência.
- **Placa sem comunicação** usa o último contato da placa vinculada e com credencial ativa. O prazo começa na configuração ou no provisionamento se ainda não houve contato. O próximo contato encerra a ocorrência.

Use **Prévia de regra** para revisar os parâmetros antes de salvar. A lista de alarmes filtra por cenário. A ocorrência guarda a evidência no instante do disparo. Ao abrir uma OS pelo alarme, a ordem corretiva recebe o local, o ambiente e o motivo do atendimento. Quando a OS foi aberta automaticamente com o diagnóstico habilitado, a ficha mostra a condição registrada e as primeiras verificações sugeridas. O técnico designado consulta o diagnóstico com acesso à ordem. Para abrir o alarme de origem é necessário acesso ao monitoramento.

A configuração usa `GET` e `PUT /climatizacao/api/v1/configuracoes/os-automatica`. Para gravar, envie `enabled`, `options` com `outside`, `target`, `restart`, `warming`, `diagnosis` e a versão vigente. Na API de regras, envie `scenario`, `variation` e `delayMinutes` conforme o cenário. O campo booleano opcional `equipmentRunning` pode acompanhar as leituras do dispositivo ou ser informado na leitura manual e de teste. Os conectores precisam entregar esse estado para verificar religamentos em produção. Use `cenario` para filtrar a API de alarmes e `GET /climatizacao/api/v1/ordens/{id}/alarme-origem` para consultar o diagnóstico da ordem com as permissões vigentes.

O worker de Climatização verifica os cenários de comunicação a cada minuto, inclusive quando nenhuma leitura chega. A regra usa o prazo configurado, que deve ser igual ou maior que o intervalo do sensor. A configuração e a revisão de regras de comunicação exigem administrador com Operações e gestão de alarmes na filial. Se o vínculo de quem configurou a regra perder a autorização, um administrador autorizado pode assumir a regra salvando-a novamente. O provisionamento MySQL concede ao worker somente os acessos necessários para consultar os sinais e registrar as ocorrências e ordens.

A placa pode chamar `POST /climatizacao/api/v1/telemetria/{sensor}/contato` usando a credencial atual, sem enviar medição. Leituras aceitas também registram o contato. O coletor atualizado confirma que alcançou o Sitrad em `POST /climatizacao/api/v1/sitrad/coletor/{id}/contato` após uma resposta válida da origem, inclusive quando ela não traz temperatura. Se a fonte fica inacessível, o Tonni preserva essa distinção na avaliação. Os alarmes de comunicação guardam o motivo e os horários sem atribuir temperatura ao disparo.

A migração 95 → 96 mantém **Fora da faixa** para regras e alarmes anteriores. A migração 96 → 97 acrescenta os dados de acompanhamento e permite ocorrências sem uma leitura de temperatura vinculada.

### Itens e serviços na abertura da ordem de Climatização

Em **Ordens de serviço → Nova ordem**, use **Itens e serviços previstos** para incluir até vinte linhas. Selecione **Serviço** para usar o catálogo da filial, **Produto** para selecionar uma peça compatível com o cliente e o equipamento ou **Manual** para digitar uma descrição. A busca filtra opções por nome ou código. Informe a quantidade e, quando aplicável, o preço unitário. A mesma seção permite editar ou remover linhas na ordem aberta. A ficha conserva a descrição e a unidade utilizadas no registro. Previsão e baixa de materiais são etapas distintas. A baixa é registrada na execução.

O administrador com permissão de gestão financeira edita os itens e seus valores. A consulta de preços segue a permissão financeira da filial. O cadastro de cliente iniciado pela ordem preserva as linhas e observações no rascunho temporário. A **Observação visível ao cliente** entra na seção de serviços do relatório de manutenção. A **Observação interna** aparece na ficha da ordem da equipe.

Execute `--migrate` com `TONNI_PRODUCT=climatizacao` antes de publicar a versão. A revisão 98 acrescenta a coluna JSON opcional `commercial_details` em `climatizacao_abertura_ordem_clima`. Inclua a tabela no backup do segmento. A operação de reversão da aplicação pode preservar a coluna para que as linhas sejam recuperadas ao republicar a versão.

Consulte as opções em `GET /climatizacao/api/v1/ordens/abertura/itens`. Na API de abertura ou edição, `fields` ou `climateFields` aceita `customerNotes` e `items`. Cada item recebe `kind`, `reference` para catálogo ou estoque, `description` para item manual, `quantity` e `unitPrice` opcional. Uma lista vazia remove os itens previstos, enquanto a omissão preserva as linhas gravadas.

### Busca de cliente e cadastro de itens pela ordem de Climatização

Em **Ordens de serviço → Nova ordem**, use **Pesquisar cliente** para localizar clientes ativos da filial. A permissão de clientes libera a busca por CPF/CNPJ, e-mail e telefone, incluindo os contatos ativos do cadastro. Quem tem somente a permissão de ordens pesquisa pelo nome. A consulta é paginada e os termos da busca ficam fora dos registros de auditoria.

Em **Itens e serviços previstos**, use **Cadastrar serviço** ou **Cadastrar produto**. Ao abrir o cadastro, o Tonni grava o formulário em **Meus rascunhos**. O cadastro usa a mesma página de serviço ou estoque usada para editar. Ao salvar, o item volta selecionado na ordem com quantidade inicial de uma unidade. O serviço recebe o valor padrão quando informado e aceito na ordem. Para produto, informe o preço na própria ordem. **Cancelar** abre o rascunho com os dados preenchidos. A permissão de gestão financeira controla o cadastro de serviços. O atalho de produto também exige gestão de estoque.

Na API, envie a pesquisa no corpo de `POST /climatizacao/api/v1/ordens/clientes/pesquisar`. Use `q` e `page`. Para cadastrar e incluir um item em uma operação, use `POST /climatizacao/api/v1/ordens/rascunhos/{id}/servicos` com `version` e `service` ou `POST /climatizacao/api/v1/ordens/rascunhos/{id}/produtos` com `version` e `product`. Preserve o identificador `operation` do cadastro ao reenviar. A gravação do catálogo e a inclusão da linha são confirmadas juntas.

### Rascunhos e endereço de atendimento em Climatização

Use **Salvar rascunho** em **Ordens de serviço → Nova ordem** para guardar um formulário parcialmente preenchido. Abra **Meus rascunhos** para retomar ou descartar um registro. A lista usa a empresa, a filial e a conta em uso. Concluir o cadastro cria a ordem e retira o rascunho da lista na mesma transação. Se duas abas alterarem o registro, reabra o rascunho antes de refazer a alteração.

Em **Endereço do atendimento**, selecione o endereço do local, o endereço principal do cliente, um endereço detalhado do cadastro ou **Outro endereço**. O formulário aceita CEP, rua, número, complemento, bairro, cidade e UF. Use **Atualizar mapa** para preparar a consulta e **Abrir no Google Maps** para consultar o endereço em outra aba. O endereço gravado aparece na ficha e no relatório de manutenção.

Para habilitar o mapa incorporado, configure `Tonni__ClimateMapsEmbedKey` com uma chave de navegador restrita à API Maps Embed e aos domínios do ambiente. A consulta externa começa quando o usuário aciona o mapa. [Documentação do Google Maps Embed](https://developers.google.com/maps/documentation/embed/get-api-key)

A revisão 99 de Climatização cria `climatizacao_rascunho_ordem_clima` e acrescenta `service_address` em `climatizacao_abertura_ordem_clima`. Inclua as duas tabelas no backup do segmento. Execute `--migrate` antes da atualização da aplicação. A conta web recebe `SELECT, INSERT, UPDATE, DELETE` na tabela de rascunhos.

A API de rascunhos fica em `/climatizacao/api/v1/ordens/rascunhos`. Use `draftVersion` na abertura para vincular a conversão à versão que o usuário editou. Os endereços do cadastro são consultados por `GET /climatizacao/api/v1/ordens/abertura/enderecos?cliente={id}&local={id}`. O campo `fields.serviceAddress` na abertura ou `climateFields.serviceAddress` na edição recebe `source` com `local`, `cadastro` ou `manual`, mais `registryId` ou os campos do endereço manual quando aplicáveis.

### OS automática por alarme e cliente em Climatização

Em **Clientes → Editar cliente**, use **Observações** para registrar informações da filial e use **Editar endereços detalhados da filial** para abrir o cadastro de CEP, logradouro, número, complemento, bairro, município e UF. Cadastro e edição do cliente usam a mesma página de formulário.

Em **Abrir OS automática para este cliente**, escolha:

- **Herdar do geral** segue **Minha empresa → Atendimento** e a opção de abrir OS na regra de alarme do sensor. Quando ambas permitem a abertura, a ordem usa o responsável da regra. A configuração da empresa começa habilitada para preservar as regras já em operação.
- **Sim** abre uma OS nos próximos alarmes ativos daquele cliente e encaminha a ordem ao responsável da ficha. Essa preferência vale mesmo com a abertura automática geral ou do sensor desligada.
- **Não** impede a abertura automática para o cliente naquela filial.

A edição da preferência exige gestão de clientes e de alarmes e autorização para criar e atribuir ordens na filial. O responsável precisa ter conta e vínculo ativos na filial, com permissão de Operações. Se perder a elegibilidade, o alarme registra o motivo para revisão. O histórico do alarme apresenta a decisão aplicada na abertura e mantém o vínculo com a ordem gerada. A abertura manual segue disponível conforme as permissões. A programação de manutenções preventivas conserva as próprias regras.

A API de clientes recebe `climateProfile.notes` e `climateProfile.alarmOrder`. Os modos são `herdar`, `sim` e `nao`. Envie `assignee` em `sim`. Omitir `alarmOrder` numa edição preserva a preferência gravada. Enviar o modo `herdar` restaura a regra geral. O campo `useSensorAutomaticOrders` em `PUT /climatizacao/api/v1/configuracoes/empresa/atendimento` controla a regra geral da empresa. A migração 94 → 95 acrescenta os campos e valida o vínculo do responsável à filial.

### Carteira de clientes de Climatização

Em **Clientes**, busque por nome ou CPF/CNPJ e escolha **Todos**, **Ativos** ou **Inativos**. As contagens acompanham a busca. A lista oferece 10, 25, 30, 50 ou 100 itens por página. A lista usa o tipo da ficha e consulta o documento nas fichas anteriores sem seleção. A coluna Cidade/UF reúne endereços e locais ativos da filial. O telefone da ficha tem prioridade. Se estiver em branco, a lista consulta os contatos ativos e o telefone de referência. **Com acesso próprio** recorta os clientes com acesso ativado e vigente ao Espaço do Cliente.

Use a seleção da página para arquivar ou restaurar clientes em lote. A operação confere a filial, os locais ativos e a versão de todos os registros antes da alteração. Quando algum cliente impede o arquivamento, a seleção inteira fica disponível para revisão e a listagem informa o motivo. O formulário de edição e o botão **Cancelar** preservam busca, situação e página.

A API `GET /climatizacao/api/v1/clientes/carteira` recebe `q`, `situacao`, `portal`, `p` e `tamanho`. `POST /climatizacao/api/v1/clientes/situacao-em-lote` recebe `active` e `selected`, com `id` e `version` para cada ficha. A ação é auditada com os mesmos eventos da alteração individual. Os dois endpoints exigem a permissão **Clientes** na filial atual.

### Locais atendidos e preventivas de Climatização

Em **Locais atendidos**, use a busca, o filtro de cliente e a situação para abrir o local da filial. **Cadastrar local** e **Editar local** abrem o mesmo formulário de página inteira. Preencha o nome, o telefone, o endereço com CEP e complemento, os dados de acesso e a observação. Use o endereço em texto livre para fichas antigas ou endereços sem detalhamento. A ficha mostra a situação do PMOC e oferece acesso aos ambientes. É possível criar o local inativo e ativá-lo depois. Para inativar um local em uso, encerre ou cancele as visitas conjuntas abertas e arquive os ambientes ativos.

Em **Minha empresa → Atendimento**, a administração escolhe **Uma visita por local** ou **Uma OS por equipamento**. Cada ficha de local pode seguir o padrão da empresa ou escolher um dos dois modos. No modo por local, a automação reúne as preventivas do mesmo local, filial e técnico com até sete dias corridos entre o primeiro e o último vencimento. Quando vence a primeira, o worker pode abrir as demais ordens elegíveis imediatamente. Cada ciclo conserva seu vencimento e histórico. A ficha da visita e seu relatório mostram o vencimento de cada ordem, com uma chegada e uma assinatura para a visita. O modo individual mantém as ordens disponíveis para atendimento por equipamento.

A visita automática sem horário usa a data da primeira ordem do grupo. Se a fila processar antes uma data posterior, a visita sem horário pode voltar ao vencimento anterior quando todas as ordens couberem na janela. Visitas agendadas mantêm o horário. Visitas iniciadas, canceladas e concluídas conservam seus vínculos. Uma rotina de horímetro precisa da leitura que dispara seu próprio ciclo. Ao reunir ordens, o worker verifica o acesso do responsável pela automação, o equipamento, o técnico e a vigência do contrato. Se uma rotina falhar nessas verificações, sua tarefa continua disponível para o processamento normal. O reenvio de um ciclo já gerado recupera a ordem original.

O provisionamento concede à conta do worker de Climatização leitura dos campos de evidências, prazos e modo preventivo do perfil da empresa. A atualização aplica essa concessão específica em instalações existentes com `--mysql-prepare`.

A API de cadastro e edição de clientes aceita `climateProfile` com `personType` (`fisica` ou `juridica`) e `phone`. A API de locais em `/climatizacao/api/v1/ativos/locais` usa `place` para o detalhamento, telefone, observação e `preventiveMode`, além de `city`, `state` e `active` no formulário de entrada. Os valores de modo são `visita-local` e `ordem-equipamento`. Em branco, o local herda o padrão. A configuração da empresa é versionada em `PUT /climatizacao/api/v1/configuracoes/empresa/atendimento`. A migração 70 → 71 acrescenta os campos de forma opcional para manter as fichas anteriores utilizáveis.

### Evidências de execução de Climatização

Em **Minha empresa → Atendimento**, selecione se a execução da OS exige foto, assinatura do cliente ou ambas. As opções e a revisão da configuração ficam na ordem na abertura. Fichas antigas conservam a configuração anterior. Um procedimento também pode exigir foto pela própria revisão.

Na etapa **Execução da manutenção**, selecione uma foto JPEG ou PNG válida, com até 2,2 MB no formulário online. Se precisar conferir a baixa de peças, abra a prévia antes de selecionar a foto. Para assinar, informe o responsável, colha o desenho, confirme a assinatura e registre a ciência. Um novo traço ou o botão **Limpar assinatura** exige nova confirmação. A foto e a assinatura aparecem no histórico para quem tem acesso à ordem. No modo de campo, a fila conserva o registro no dispositivo e envia ao recuperar a conexão. O servidor confere a atribuição, a versão e as evidências.

Uma foto ou assinatura que já foi anexada à visita registrada pode atender à regra daquela ordem. Quando o registro de um atendimento anterior ainda precisa de evidência, a ordem continua aberta. A validação da foto exige que o JPEG ou PNG possa ser aberto. Um arquivo que só tenha o cabeçalho de imagem é recusado.

`PUT /climatizacao/api/v1/configuracoes/empresa/atendimento` aceita `requireAttendancePhoto` e `requireCustomerSignature` junto com `version` e `preventiveMode`. Omitir as duas novas opções conserva os valores configurados. A fila do modo de campo informa `photoRequired`, `signatureRequired` e, quando necessário, `signatureSignerRequired` na etapa. Envie `evidence` e `signature` nos campos de imagem da transição. A identificação vai em `fieldReport.signer` com nome, vínculo opcional e confirmação. A migração 71 → 72 acrescenta a configuração e sua revisão por ordem.

### Prazos por prioridade de Climatização

Em **Minha empresa → Atendimento → Prazos por prioridade**, informe as horas para chegar e resolver nas prioridades **Baixa**, **Normal**, **Alta** e **Emergência**. Cada meta é opcional. Se preencher ambas, a chegada deve vencer até a resolução. As horas correm a partir da abertura, inclusive fora do horário comercial. A ficha apresenta as datas no horário de São Paulo. A data civil usada na agenda e no filtro convencional de ordens atrasadas continua disponível.

A ordem guarda a revisão da empresa. Quando a prioridade muda antes da chegada ou resolução, as novas metas usam a revisão original e a data e hora originais de abertura. Depois desses eventos, a ficha mantém a prioridade usada para avaliar as metas. As origens automáticas e avulsas sem prioridade indicada usam **Normal**. Ordens anteriores e atendimentos lançados como já realizados ficam com os registros históricos que possuíam.

Em **Ordens de serviço → Prazos de atendimento**, selecione **Com metas** ou **Em atraso ou fora do prazo**. A ficha apresenta as metas, os horários registrados e a situação de cada uma. Em atendimento individual, use **Registrar chegada**. Em uma visita conjunta, o registro da visita chega a todas as ordens vinculadas. No modo de campo, a sincronização do andamento **Em execução** marca a chegada individual pelo horário em que o servidor recebe o primeiro registro. A resolução usa o avanço da execução técnica, após aprovação quando exigida. Se o atendimento for resolvido sem chegada registrada, a ficha indica **Sem registro** para essa meta.

Na API, o atendimento da empresa recebe `deadlines` com `priority`, `arrivalHours` e `resolutionHours`. Omitir o campo preserva as regras. Enviar uma lista vazia desativa as metas para novas ordens. A chegada individual usa `POST /climatizacao/api/v1/ordens/{id}/chegada` com `version`. A carteira aceita `prazo=com-metas` ou `prazo=fora-do-prazo`. A migração 72 → 73 acrescenta a configuração e os marcos por ordem.

### Gastos na ficha do equipamento no Espaço do Cliente

Em **Minha empresa → Atendimento → Espaço do Cliente**, o administrador da matriz com **Financeiro** pode habilitar **Mostrar gastos de manutenção ao cliente**. A migração 73 → 74 inicia essa opção desligada. O portal consulta a configuração a cada abertura da ficha. Na prévia administrativa, a consulta dos valores também exige **Financeiro**.

O convidado abre **Locais e equipamentos** e seleciona o código do equipamento. A ficha segue a empresa, a filial, o cliente e o local do acesso. Quando a divulgação está ligada, mostra **Pago nos últimos 12 meses** e **Total pago** em reais. O botão **Voltar aos equipamentos** conserva o local e a página selecionados.

Os totais usam as baixas ativas de recebimentos de ordens concluídas de manutenção vinculadas ao equipamento. A data da baixa determina o período de 12 meses, que termina na data atual em São Paulo. O estorno retira a baixa original da apuração. A baixa de um fechamento agrupado é rateada pelos valores originais das ordens incluídas. O rateio usa centavos e soma o valor de cada baixa, mesmo quando o fechamento teve ajuste ou pagamento parcial. As consultas ao resumo ficam na auditoria da filial.

Na API, `PUT /climatizacao/api/v1/configuracoes/empresa/atendimento` aceita `showCustomerMaintenanceSpending` e mantém a configuração ao omitir o campo. `GET /climatizacao/api/v1/clientes/{cliente}/espaco?equipamento={id}` consulta a prévia da ficha. A sessão do convidado usa a rota `/climatizacao/espaco-cliente/{cliente}?aba=locais&equipamento={id}`.

### Pedidos por QR na Climatização

Em **Minha empresa → Atendimento → Pedido pelo QR do equipamento**, o administrador da matriz com **Operações** e **Clientes** pode alterar **Aceitar pedidos de atendimento pelo QR**. A configuração vale para todas as filiais da empresa. A migração 74 → 75 mantém o recebimento ativo para preservar as etiquetas em circulação.

Ao pausar, o formulário público recusa novos envios e a ficha do equipamento indica **Pausada pela empresa**. A pausa também impede emitir e renovar etiquetas. A triagem e o histórico dos pedidos anteriores seguem disponíveis, inclusive para converter os pedidos pendentes em ordens. Durante a pausa, a equipe ainda pode suspender uma etiqueta de equipamento individualmente. Ao reativar o recebimento, as etiquetas que continuaram vigentes voltam a funcionar com o mesmo código.

A API usa `acceptQrServiceRequests` em `PUT /climatizacao/api/v1/configuracoes/empresa/atendimento`. Omitir o campo conserva o valor configurado. O servidor confere a configuração antes de persistir cada envio e usa a versão do perfil na alteração de política. A auditoria registra a alteração e o administrador responsável.

### Carteira de comissões de Climatização

Acesse **Comissões de serviço** pelo relatório de custos ou pela ficha do cliente. A filial selecionada define as comissões disponíveis. O filtro de situação separa as comissões que aguardam recebimento, estão disponíveis, têm repasse em aberto ou parcial, foram repassadas, tiveram o repasse cancelado ou estão arquivadas. Escolha o tamanho da página e use **Remover filtro de cliente** para conservar datas, técnico e situação.

Os totais usam período, cliente e técnico. **Valor repassado** inclui as baixas parciais, **Saldo pendente** mostra a parte ainda a repassar das comissões abertas e **Saldo cancelado ou arquivado** mostra a parte encerrada sem pagamento. O seletor informa a quantidade em cada situação. Ao abrir a ficha, confira a cobrança de origem e o repasse do técnico. A inclusão do repasse continua condicionada à quitação da cobrança quando há base a receber.

Em **Regras de comissão**, o administrador com Financeiro seleciona um técnico com acesso à Operação da filial. A criação oferece pessoas sem regra naquela filial. A edição mantém o técnico vinculado e permite ativar ou inativar a regra. A escolha do tipo define se o valor se refere a percentual sobre serviço ou a reais por OS. O fechamento usa a regra ativa e guarda as condições aplicadas. A geração retroativa começa por uma prévia com as regras vigentes no momento da consulta.

A API `GET /climatizacao/api/v1/custos/comissoes/carteira` recebe `inicio`, `fim`, `tecnico`, `cliente`, `situacao`, `p` e `tamanho`. Devolve os totais, as contagens e a página. A rota `GET /climatizacao/api/v1/custos/comissoes` mantém o formato de lista para os clientes existentes. Ambas exigem Financeiro na filial, e as regras e o lançamento do repasse ficam na área do administrador.

### Parcelas e baixa no cadastro em Climatização

Em **Lançamentos de Climatização → Cadastrar lançamento**, o administrador com Financeiro define o tipo, o valor total, o primeiro vencimento e a quantidade de parcelas. O cliente é opcional para recebimentos avulsos. A despesa avulsa exige cliente ou fornecedor. Quando há ordem ou contrato, a validação exige o cliente correspondente da filial. A observação fica separada da descrição e acompanha a ficha, a prévia do lançamento e o CSV financeiro.

O parcelamento cria títulos mensais da mesma série. Quando o mês tem menos dias que o primeiro vencimento, a parcela vence no último dia desse mês. O Tonni distribui os centavos restantes pelas primeiras parcelas para fechar o valor total. A ficha permite abrir qualquer parcela e consultar seu vencimento, saldo e situação. A edição de uma parcela conserva o tipo e os vínculos de origem da série.

Ao marcar **Já foi recebido ou pago**, informe a data efetiva da baixa e a forma utilizada. A conta de caixa é opcional. O Tonni registra o valor integral de cada parcela na mesma data e grava os movimentos junto com os lançamentos. A ficha permite estornar uma baixa conforme as regras existentes. O reenvio com o mesmo identificador recupera os lançamentos já criados e o reenvio alterado é recusado.

A API `POST /climatizacao/api/v1/recebimentos` aceita os campos opcionais `note`, `installments` e `initialPayment`. A baixa inicial recebe `date`, `method` e `accountId`. O GET da ficha devolve as parcelas vinculadas. Na atualização, `note` omitida conserva a observação e o valor vazio limpa esse campo. A migração 65 → 66 altera somente `climatizacao_lancamento_clima` no banco local. A nova relação entre parcelas usa empresa, filial e identificador de origem.

### Situação biométrica na carteira de trabalhadores de SST

A migração SST 90 → 91 acrescenta a coluna opcional `biometric_status` em `sst_trabalhador_vinculo`. Execute `--migrate` com `TONNI_PRODUCT=sst` antes de publicar a atualização da web. A coluna integra o backup normal do segmento e usa as permissões da tabela existente. Vínculos anteriores, importações e novos vínculos de transferência começam com situação **Não informada**. O vínculo arquivado na origem conserva sua situação.

Administradores com Operações podem consultar e atualizar a classificação na filial em uso. A carteira da API aceita `biometria=cadastrada`, `biometria=sem-cadastro` ou `biometria=nao-informada` em `GET /sst/api/v1/estrutura/trabalhadores/carteira`. As rotas de cadastro e edição recebem `biometricStatus` com os mesmos valores. Omissão preserva o valor gravado. `nao-informada` limpa a classificação. A auditoria registra o filtro e as alterações sem incluir a classificação no evento. O campo registra somente a situação declarada no vínculo.

### Cor do GHE no laudo de insalubridade

A migração SST 91 → 92 acrescenta `group_color` em `sst_laudo_tecnico`. Execute `--migrate` com `TONNI_PRODUCT=sst` antes de atualizar a web. A coluna é opcional, usa as permissões da tabela e integra o backup de SST. Os laudos e as revisões anteriores conservam a apresentação gravada.

A API de laudos em `/sst/api/v1/laudos` aceita `groupColor` em `#RRGGBB` no laudo de insalubridade. Na edição, a omissão preserva a cor gravada e o valor vazio remove o destaque. A prévia informa a cor e as linhas destacadas em `snapshot.groupAppearance`. A publicação incorpora a configuração confirmada aos arquivos da revisão.

### Arquivamento e restauração de checklists de SST

`POST /sst/api/v1/checklists/situacao-em-lote` recebe `active` e `selection`, com 1 a 25 itens de `id` e `version`. `active: false` arquiva os modelos e `active: true` restaura. O administrador pode alterar apenas checklists da filial em uso. Uma versão desatualizada ou uma seleção de outra filial impede todo o lote. A resposta informa `changed`, o total de modelos alterados. A auditoria registra cada alteração efetiva. As revisões preservadas nas inspeções continuam disponíveis independentemente da situação do modelo.

### Inspeções programadas de SST

A lista `GET /sst/api/v1/inspecoes` e o relatório `GET /sst/api/v1/inspecoes/relatorio` aceitam `situacao=programadas` para as inspeções em aberto com data posterior a hoje, no fuso de São Paulo. O relatório aceita `tipo` para conservar o recorte da lista. A API do painel retorna `scheduled` por tipo dentro do estabelecimento e período informados. `open` continua incluindo todas as inspeções em aberto do recorte. O painel e as consultas respeitam as permissões e atribuições da filial.

### Prazos periódicos de SST

A migração 92 → 93 acrescenta `risk_assessment_on` e `management_certificate_until` em `sst_programa_risco`, e `risk_assessment_on` e `risk_review_due_on` em `sst_programa_risco_revisao`. Os campos aceitam nulo para registros anteriores. Faça backup das tabelas afetadas antes de executar o worker com `TONNI_PRODUCT=sst` e `--migrate`. O modelo de instalação inicial cria os mesmos campos. Compare o conteúdo anterior e as versões dos demais segmentos após a aplicação.

`GET /sst/api/v1/agenda/obrigacoes` filtra os dois prazos por `tipo`. Os itens `pgr-revisao-riscos` e `pcmso-relatorio-analitico` incluem `legalReferenceDay` e `day` em formato ISO. A prévia do PGR inclui `riskReviewDueOn` quando a avaliação tem data. A agenda considera a última revisão do PGR com avaliação datada e a emissão original do período mais recente do PCMSO. A data de emissão considera o fuso de São Paulo. O prazo anual do PCMSO exige Relatórios na filial. As ações clínicas do relatório mantêm a autorização clínica própria.

### Reavaliação do PGR por ocorrência

A migração de SST 93 → 94 adiciona `sst_pgr_ocorrencia` e a chave composta da revisão. Cada ocorrência resolvida aponta para uma revisão do mesmo PGR, empresa e filial. A conta do aplicativo lê e insere ocorrências. Atualizações se limitam ao vínculo com a revisão e à justificativa de cancelamento. Em instalações existentes, aplique a migração com o worker e reaplique as concessões restritas definidas em `LocalBootstrap.cs`.

`GET /sst/api/v1/agenda/obrigacoes` expõe os itens `pgr-ocorrencia` com `relatedProgram`. A coleção `GET /sst/api/v1/prevencao/pgr/{id}/ocorrencias` exige administrador com Operações e Relatórios. O `POST` na coleção recebe data, motivo, contexto e identificador de operação. O cancelamento está em `POST /sst/api/v1/prevencao/pgr/{id}/ocorrencias/{occurrence}/cancelar` e grava a justificativa. A emissão usa a prévia e exige `confirmReviews: true` quando há ocorrências elegíveis. Novas ocorrências alteram o identificador da prévia. A gravação da revisão e dos vínculos acontece na mesma transação.

### Recorte do painel de acidentes em SST

Os GETs `/sst/api/v1/acidentes/painel` e `/sst/api/v1/acidentes` aceitam `grupo`, `empregador`, `pai` e `de`/`ate`. `empregador` é o identificador do vínculo do cliente na filial e `pai` identifica o estabelecimento. `grupo` consulta a classificação atual desse vínculo. Os filtros se acumulam. Combinações sem registros devolvem lista vazia ou totais zerados. O contrato de resposta do painel continua com situação e quantidade. Seu recorte exige Relatórios e Operações, usa a data de São Paulo e inclui somente ocorrências ativas acessíveis. A lista mantém seus filtros adicionais de situação e arquivo.

A filial vem do contexto autorizado. Os identificadores dos filtros nunca trocam a filial. O painel mantém auditoria de consulta e envia `Cache-Control: no-store`. A alteração usa as tabelas atuais e dispensa migração.

### Referências de preparação do eSocial

A preparação local acrescenta `deadline` às carteiras e fichas dos eventos. Em `GET /sst/api/v1/agenda/obrigacoes`, os itens de origem `esocial-preparacao` expõem o destino em `esocialPreparation`. A leitura exige Operações e autorização clínica na filial. A exposição do PPP exige também Relatórios. A lista usa aceite e recibo em produção da origem atual para encerrar a pendência. O processamento em produção restrita conserva o próprio histórico.

As referências consideram fins de semana e feriados nacionais de data fixa. A referência do término de afastamento usa o dia seguinte ao último dia informado como data de retorno, que deve ser conferida. A data de exposição deve refletir o marco aplicável de obrigação, ingresso ou alteração. As informações faltantes e os casos especiais exigem conferência. Nenhuma migração é necessária para este cálculo. [Manual de Orientação do eSocial](https://www.gov.br/esocial/pt-br/documentacao-tecnica/manuais/mos-s-1-3-consolidada-ate-a-no-s-1-3-13-2026.pdf)

### Regressão da troca de contexto nos cadastros

`tests/local-form-context.mjs` usa os hosts locais informados em `TONNI_LOCAL_ROUTE_ORIGINS`. Configure `TONNI_LOCAL_FORM_SCENARIOS` com o caminho de um JSON de contas fictícias na pasta temporária da tarefa. Em cada propriedade com a pasta do segmento, informe `owner.user` e `owner.password`, os identificadores `company`, `head` e `other` da primeira empresa e das duas filiais, e `otherCompany` e `otherHead` da segunda empresa e de sua matriz. Use um administrador fictício com Clientes nas três unidades e usuário no padrão `qa-rot-xxxxxxxx-responsavel`, em que `xxxxxxxx` são oito dígitos hexadecimais. O teste cria e edita registros fictícios na matriz da primeira empresa e verifica a recusa após selecionar as demais unidades. A limpeza deve usar os identificadores das empresas fictícias do cenário.

### Regressão de permissões com cadastros abertos

`tests/local-form-revocation.mjs` usa os hosts locais de `TONNI_LOCAL_ROUTE_ORIGINS` e o JSON de `TONNI_LOCAL_REVOCATION_SCENARIOS`. Por segmento, informe duas contas fictícias, `owner` e `editor`, com `user` e `password`. Ambas começam administrativas na matriz `head` e filial `other` da `company`. Identifique o vínculo do editor na matriz em `member` e a conta do editor em `assignee`. Informe também `client`, `contact` e `address` ativos da matriz. Para Água e Gás, inclua `waterOrder`, um pedido atribuído ao editor, na etapa de pedidos e com preço vigente no bairro Centro. Use contas com nomes no padrão `qa-rot-xxxxxxxx-responsavel` e `qa-rot-xxxxxxxx-editor`, em que `xxxxxxxx` são oito dígitos hexadecimais. O teste altera concessões, cria cliente e ordem fictícios e verifica a seleção do endereço de Água e Gás. A limpeza usa os identificadores das empresas fictícias do cenário.

### Fila de campo e revogação de acesso

A consulta de contexto da API fornece `userId` para que a fila confirme o titular e a filial antes de tentar sincronizar. A confirmação de revogação ou reatribuição limpa o rascunho, as evidências e a identificação da ordem no dispositivo. A situação pode ser consultada até a pessoa selecionar **Limpar da fila**. O cache de campo v20 inclui a limpeza, o reenvio automático, a lista paginada, o encerramento da sessão nas abas abertas, os limites de espera e a retomada independente por ordem. Depois da publicação, a aplicação precisa ser aberta com acesso à rede para atualizar o cache.

Execute `node --test tests/field-queue.mjs` para conferir a limpeza e a compatibilidade com comprovantes gravados anteriormente. `node tests/local-field-access.mjs` verifica a autorização usando os hosts locais de `TONNI_LOCAL_ROUTE_ORIGINS` e um JSON em `TONNI_LOCAL_FIELD_SCENARIOS`. Por segmento, forneça `owner` e `technician`, com usuário fictício no padrão `qa-rot-xxxxxxxx-responsavel` e `qa-rot-xxxxxxxx-tecnico` e a senha correspondente. Informe `company`, `head`, `other`, `ownerId`, `assignee`, `member` (vínculo do técnico na matriz), `client`, `due` e quatro ordens com identificador `id`, etapa de campo `stage` e `mode` igual a `acesso`, `reatribuicao`, `conflito` ou `filial`. O técnico começa com Operações na matriz e apenas Clientes na outra filial. Os cenários são fictícios e devem ficar na pasta temporária da tarefa.

### Reenvio de conclusões de campo com anexos

Enquanto a tela estiver aberta e conectada, a fila repete envios pendentes depois de falhas de comunicação, respostas 408 ou 429 e erros 5xx. O intervalo começa em dois segundos e aumenta até 30 segundos. Cada tentativa usa o mesmo identificador, a mesma versão e os mesmos dados. O servidor recupera o resultado gravado ou a aprovação já decidida. Uma aprovação devolvida exige revisão e novo envio.

O histórico guarda uma única conclusão e seus anexos. Para conclusões gravadas a partir desta atualização, reutilizar o identificador com outra versão, resposta ou arquivo recebe conflito. O comprovante usado para essa comparação fica no registro privado existente. A atualização dispensa migração do MySQL.

Para repetir o teste HTTP, use `node tests/local-field-replay.mjs` com `TONNI_LOCAL_ROUTE_ORIGINS` e `TONNI_LOCAL_FIELD_REPLAY_SCENARIOS`. Por segmento, configure um administrador e um técnico fictícios em `owner` e `technician`, com usuário e senha, e informe `company`, `head`, `stage` e os identificadores de dois campos obrigatórios de arquivo em `fields`. Em `orders`, informe `id`, `title` e `mode` para cada ordem atribuída. Use `direct` para conclusão direta e `approval` e `reject` para ordens na revisão do fluxo com aprovação obrigatória.

Em Segurança Eletrônica, prepare também as ordens `browser-direct` e `browser-approved`. Aponte `TONNI_BROWSER_ORIGIN` para o host local e `TONNI_BROWSER_PROFILE_ROOT` para a pasta temporária da tarefa. Execute `node tests/browser.mjs --reenvio-campo browser-direct` e `node tests/browser.mjs --reenvio-campo browser-approved`. Cada execução usa uma ordem fictícia nova.

### Preparação da lista no modo de campo

A API `/{segmento}/api/v1/campo/fila` aceita `depois`. A consulta inicial pode omitir o parâmetro ou passar `0`. Continue com o valor `proximo` da resposta, inclusive se `orders` estiver vazio. A enumeração termina quando `proximo` for nulo. Cada chamada examina até 50 ordens candidatas depois de excluir aprovações pendentes, e o avanço usa a sequência estável da ordem. A sessão revalida o contexto e as permissões a cada página.

A tela reúne as páginas autorizadas, ordena por prazo e exibe até 20 ordens por página. O dispositivo substitui a lista local após completar a consulta da mesma filial. Se uma página falhar, preserva a lista, os rascunhos e os envios pendentes e repete a atualização enquanto estiver conectado. A atualização do sistema dispensa migração.

Para repetir a regressão, configure `TONNI_LOCAL_FIELD_PAGE_SCENARIOS` e `TONNI_LOCAL_ROUTE_ORIGINS` e execute `node tests/local-field-pagination.mjs`. Em cada segmento, informe `technician` e `owner` com usuário e senha fictícios, `company`, `head`, `other` e `stage`. O cenário usa 52 ordens em aprovação, 51 com etapa reservada ao administrador e 55 executáveis atribuídas ao técnico. Insira as restritas antes das executáveis para testar uma página inicial vazia. Em `ordered` e `byDue`, informe as 55 ordens com `id`, `title` e `number`, pela sequência e pelo prazo, respectivamente. Inclua `excluded` com os identificadores bloqueados, `secondary` com a ordem da outra filial e `browserOrder` com a última ordem pelo prazo.

Em Segurança Eletrônica, use também `node tests/browser.mjs --fila-campo`, com `TONNI_BROWSER_ORIGIN` e `TONNI_BROWSER_PROFILE_ROOT` apontados para o host e os arquivos de teste locais. Após preparar a fila com conexão, o teste abre a última ordem e registra um andamento fictício sem conexão.

### Encerramento da sessão no modo de campo

O botão **Sair** sinaliza o encerramento na própria aba e nas demais abas do segmento, antes de apagar o IndexedDB. A fila cancela consultas, tentativas de envio e novas gravações locais. As operações pendentes que ainda estavam no dispositivo são descartadas. A solicitação de saída encerra a sessão no servidor. Os dados de outros segmentos têm armazenamento separado.

Os dados locais carregam a geração de armazenamento vigente quando a lista foi preparada. Se o navegador não puder concluir a exclusão durante a saída, a abertura seguinte limpa a geração anterior assim que o armazenamento estiver acessível.

Execute `node tests/browser.mjs --encerrar-campo <segmento>` com `TONNI_BROWSER_ORIGIN`, `TONNI_BROWSER_PROFILE_ROOT` e `TONNI_LOCAL_FIELD_LOGOUT_SCENARIOS`. No JSON, selecione o produto e configure `technician` e `owner` com usuário e senha fictícios, `company`, `head`, `stage`, `technicianOrder` e `ownerOrder`. Cada ordem tem `id` e `title` e começa em uma etapa de campo atribuída à conta correspondente.

### Limites de espera da fila de campo

Cada consulta da fila ou do contexto tem 30 segundos. Cada envio tem 90 segundos para transmitir os dados e receber a resposta completa. Após esse prazo, a fila conserva o rascunho e a operação pendente e repete a tentativa com o mesmo identificador, versão e conteúdo. A saída continua cancelando as solicitações em andamento.

Execute `node tests/browser.mjs --tempo-campo <segmento>` com `TONNI_BROWSER_ORIGIN`, `TONNI_BROWSER_PROFILE_ROOT` e `TONNI_LOCAL_FIELD_TIMEOUT_SCENARIOS`. No JSON, selecione o produto e informe `owner`, `technician`, `company`, `head`, `stage`, `fields` com as duas chaves dos anexos obrigatórios e `standard` e `fullTiming` com o identificador `id` e o título `title` das ordens fictícias. Cada ordem começa em uma etapa de campo atribuída ao técnico. O teste usa prazos acelerados por padrão. Com `TONNI_LOCAL_FIELD_TIMEOUT_FULL=1`, usa os limites do próprio aplicativo e uma ordem de teste separada.

### Processamento de ordens independentes na fila de campo

Cada ordem mantém a sequência em que seus registros foram salvos. Após uma falha temporária, a rodada adia os registros daquela ordem e segue com as demais. Ao tentar novamente, transmite a operação pendente com o mesmo identificador e a mesma versão. Uma recusa de versão marca o registro e os envios posteriores da mesma etapa como **Conflito · exige revisão**, com as respostas e os rascunhos disponíveis para conferência.

Execute `node tests/browser.mjs --ordens-campo <segmento>` com `TONNI_BROWSER_ORIGIN`, `TONNI_BROWSER_PROFILE_ROOT` e `TONNI_LOCAL_FIELD_INDEPENDENT_SCENARIOS`. Para cada produto, informe `owner` e `technician` com usuário e senha fictícios, `company`, `head`, `stage` e três ordens atribuídas ao técnico na etapa de campo. Informe `id` e `title` para `first`, `independent` e `conflict`. O teste simula uma resposta ausente, uma sequência de erros temporários e uma atualização da terceira ordem por outra sessão.

## Verificação operacional

- Verifique `/{segmento}/saude` e o catálogo público antes de abrir tráfego.
- Observe falhas HTTP, tempo de resposta, recusas de origem, disponibilidade do MySQL e filas. Cada tabela `{segmento}_fila` registra tentativas, sucesso, falha e próxima tentativa. Registre alertas para jobs antigos e para eventos do eSocial em estado incerto.
- Homologue retenção clínica e financeira, proteção dos backups, recuperação da identidade e permissões de scanner e armazenamento antes da publicação.
