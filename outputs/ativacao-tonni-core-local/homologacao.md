# Ativação local dos sete módulos do Tonni Core

**Situação em 15 de dezembro de 2026.** Homologação conjunta em ambiente isolado concluída para Logística, Advocacia, Contabilidade, Recarga de Veículos, Busca de Editais, Videoconferência Corporativa e Óticas. A virada no `127.0.0.1:3306/tonni_core` aguarda a recuperação dos objetos privados dos módulos originais. A conferência final do banco principal encontrou as oito versões originais, zero tabelas da expansão e o mesmo SHA-256 do arquivo de conexões.

## Banco e arquivos legados

- A consulta de origem encontrou oito módulos, 792 tabelas InnoDB e nenhuma conta ou tabela dos sete módulos novos.
- O backup SQL de 5.152.772 bytes inclui a estrutura e os dados. A cópia protegida também contém o arquivo de conexões, as chaves, as concessões dos usuários de serviço e um manifesto SHA-256. Pasta em E:\Codex-Trabalho\Tonni Core\ativacao-tonni-core-local\backup\20261215-130740.
- O MySQL registra 72 anexos de chamados, nove por módulo original. Dos 72, 48 têm nome, formato e tamanho compatíveis com imagens de demonstração do repositório. A correspondência dos metadados ainda precisa da conferência do conteúdo. Os outros 24 nem coincidem nesses critérios. A busca nos volumes conhecidos do Docker e do WSL e nas pastas de backup do projeto não encontrou o armazenamento original.
- Para liberar a virada, localizar o volume ou uma exportação S3, verificar cada chave e baixar amostras pelo Tonni. O backup SQL recupera as referências. A recuperação dos arquivos depende dos objetos originais.

## O que foi implementado

- O iniciador recusa configuração incompleta em `--somente-executar`, mantém as credenciais de migração fora dos processos web e worker e abre o proxy depois da verificação interna dos módulos. O arquivo inválido de conexões é reportado sem exibir seu conteúdo.
- O iniciador ganhou `--smtp-local` para a caixa Mailpit. Os demais inícios continuam coletando mensagens em `.eml`. O script de auxiliares inicia e encerra os serviços portáteis da sessão, com checagem de portas e identidade dos processos.
- O backup foi restaurado na porta 53397. As 791 somas de verificação das tabelas dos módulos originais coincidiram antes e depois do provisionamento. A restauração passou a ter 1.156 tabelas e 15 versões. Os sete módulos registraram versão 15 e três contas fictícias cada.
- O ensaio simulou uma interrupção em Logística. O provisionador recuperou o índice ausente e retornou à versão 15 sem duplicar empresas ou credenciais. As 14 contas de serviço leram suas tabelas e receberam recusa ao tentar consultar outro módulo.

## Verificações

- Compilação .NET concluída com zero avisos e zero erros.
- 21 testes JavaScript de inicialização, rastreio e privacidade e dois testes .NET de leitura de XML aprovados.
- HTTP em base exclusivamente fictícia percorreu 353 rotinas, 240 formulários e 2.735 controles. Os sete segmentos completaram cadastro, consulta, edição e exclusão. SIASGnet e Portal de Compras Públicas responderam no ensaio.
- Os 15 módulos responderam às 31 verificações de saúde ao longo de 15 minutos, com os 15 workers ativos. Em 37 amostras do MySQL, o pico foi de 40 conexões sobre o limite de 151, sem recusas. A medição representa a carga do ensaio local.
- A reversão reabriu o catálogo com os oito módulos originais e oito workers. Saúde e tela de login retornaram HTTP 200 para os oito originais e HTTP 404 para os sete novos. O encerramento liberou as portas da sessão.
- O Tonni verificou o PNG no ClamAV, gravou no SeaweedFS, devolveu o mesmo arquivo e recusou acesso anônimo. O worker entregou o e-mail fictício de recuperação ao Mailpit. O teste de armazenamento também confirmou a exclusão do objeto de prova.
- Quando o scanner configurado ficou inacessível, o Tonni recusou o envio e não gravou o chamado. A resposta apresentada foi um HTTP 500 genérico.

## Evidências no navegador

- As ondas de separação repetiram as 14 confirmações da homologação anterior, na mesma ordem. O navegador verificou seleção, concorrência, reservas, validade, divergência, recontagem e cancelamento. A execução registrou 72 capturas, com 11 de ondas. [Conferência cega](onda-conferencia-cega.png) · [Onda concluída](onda-concluida.png) · [Cancelamento no celular](onda-cancelada-celular.png)
- A avaliação de Óticas e Contabilidade passou com oito permissões de inserção concedidas temporariamente a duas contas da cópia fictícia. A auditoria de encerramento confirmou a revogação das oito concessões. O escopo da virada usa logins fictícios de demonstração.
- O dispositivo OCPP fictício confirmou início, medição, encerramento e reenvio sem duplicar a cobrança. O cadastro de contabilidade, a pesquisa jurídica com fonte simulada e as consultas a fontes públicas de editais também foram exercitados no navegador.
- O assistente jurídico local leu DOCX, TXT, PDF digitalizado e PNG e transcreveu áudio em português. A primeira resposta expirou na execução simultânea. Na repetição isolada, o navegador confirmou a resposta em dois turnos e a consulta ao tribunal do processo a partir do contexto fictício. [Resposta com contexto do processo](assistente-contexto.png)
- A videoconferência passou com admissão, áudio, vídeo e encerramento de dois participantes. O LiveKit usou somente loopback. A mídia exigiu um perfil dedicado do Chrome habilitado para candidatos locais de WebRTC. [Chamada encerrada](chat-encerrado.png) · [Opção de loopback no Chromium](https://chromium.googlesource.com/chromium/src/+/master/content/public/common/content_switches.cc)

## Encerramento e limpeza

- Os dois MySQLs de teste, as instâncias web, os workers e os quatro auxiliares foram encerrados. O MySQL principal na porta 3306 seguiu em execução.
- Foram removidos cerca de 986 MB da pasta da tarefa, incluindo os arquivos compactados duplicados, a base fictícia de regressão, o cache temporário de locks do NuGet, as pastas dos testes de inicialização, a pasta vazia de uma tentativa de backup e os arquivos de teste do Mailpit e S3.
- Em `E:\Codex-Trabalho\Tonni Core\ativacao-tonni-core-local` ficaram o backup protegido, o banco restaurado do ensaio, os serviços extraídos, os artefatos da compilação e os registros dos testes. Conservar esses arquivos até validar a virada e a recuperação. As cinco capturas vinculadas neste relatório ficam na pasta de entregas do projeto.

## Retomada

1. Localizar a origem dos objetos privados. Inventariar todas as chaves, conferir os 72 objetos e abrir amostras pelo Tonni com usuários autorizados. Confirmar que o acesso anônimo continua recusado.
2. Conferir as filas e o estado dos oito módulos e atualizar o backup verificado imediatamente antes da mudança. Guardar as conexões e as chaves dos oito originais.
3. Provisionar os sete módulos no `tonni_core` com seleção explícita em `TONNI_LOCAL_PRODUCTS`, credencial administrativa restrita à sessão de provisionamento e dados fictícios. Conferir a versão, o login de demonstração e os privilégios de cada módulo antes de abrir o catálogo.
4. Iniciar uma única vez o catálogo de 15 módulos com `TONNI_EXPANSION_MODE=homologacao`, `--somente-executar` e os serviços verificados. Repetir a validação conjunta. Em caso de falha, encerrar o catálogo de 15 módulos e reabrir o de oito, preservando os registros da tentativa. Usar a restauração ensaiada apenas se for necessário recuperar o estado do banco.
