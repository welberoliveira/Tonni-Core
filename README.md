# Tonni Core

Aplicação de gestão modular em C# com ASP.NET Core 10, Razor Pages, EF Core e MySQL. O catálogo público leva a oito produtos independentes. Todos usam o banco `tonni_core`, com tabelas e credenciais de serviço separadas por segmento. Cada produto mantém sua pasta, login e versão de implantação. [Protótipo de referência](protótipo/index.html)

## Executar no Windows

Requisitos locais: SDK .NET 10, Node.js 22 ou posterior e MySQL 8.0 local. O login funciona no próprio Tonni. Para serviços auxiliares do Compose, use a opção `--com-docker`.

No primeiro provisionamento, configure `TONNI_LOCAL_MYSQL` com a conexão administrativa do servidor. Use o formato `Server=127.0.0.1;Port=3306;User ID=<administrador>;Password=<senha>;`. O provisionador cria as contas de serviço e guarda suas conexões em `.tonni-local/mysql-connections.json`. Os próximos inícios usam esse arquivo.

```powershell
node infra/start-local.mjs
```

Abra <http://localhost:5100>. O comando inicia o proxy, o catálogo, as instâncias web e os workers. No primeiro uso, cria o esquema MySQL e inclui dados fictícios em segmentos vazios. Use Ctrl+C para encerrar os processos. Para parar serviços auxiliares iniciados com Compose:

```powershell
docker --context desktop-linux compose -p tonni-local -f infra/compose.yaml stop
```

Em cada segmento, o acesso por usuário e senha começa em `/{segmento}/login`. Consulte `.tonni-local/acessos-segmentos.txt` para os acessos desta instalação. A caixa de e-mail de desenvolvimento grava arquivos `.eml` em `.tonni-local/email/{segmento}`. A fila de suporte fica em `/{segmento}/atendimento`.

Use `node infra/start-local.mjs --migrate` com `TONNI_LOCAL_MYSQL` configurado para atualizar um banco existente e as concessões das contas de serviço. Consulte o [guia de autenticação](docs/autenticacao.md) para preparar credenciais fictícias em um banco recém-provisionado ou migrar contas do ambiente anterior.

### Homologação dos sete módulos adicionais

O modo `homologacao` abre o catálogo com 15 módulos. Use um manifesto MySQL já preparado e o mesmo diretório de chaves da instalação. Em uma sessão separada do provisionamento, execute:

```powershell
$env:TONNI_EXPANSION_MODE = 'homologacao'
node infra/start-local.mjs --somente-executar
```

O modo `--somente-executar` exige as conexões web e worker de todos os módulos selecionados e aguarda a saúde de cada aplicação antes de abrir o proxy. Use `--no-build` se os artefatos já estiverem compilados em `TONNI_BUILD_ARTIFACTS`.

No Windows, [servicos-locais.ps1](infra/servicos-locais.ps1) inicia os binários portáteis do SeaweedFS, Mailpit, ClamAV e LiveKit preparados sob `<Trabalho>/servicos`. Informe a pasta com `-Trabalho`. Para o ClamAV, prepare a base em `servicos/clamav-signatures` com FreshClam e configure `Tonni__ScannerHost=127.0.0.1` e `Tonni__ScannerPort=3310`. Use `--smtp-local` para encaminhar os e-mails ao Mailpit em [localhost:58125](http://localhost:58125/). Sem essa opção, a coleta continua em arquivos `.eml`.

O script prepara um bucket privado por módulo no S3 local. Para conferir ou preparar os buckets com os serviços já em execução, use `infra/servicos-locais.ps1 -Trabalho <Trabalho> -Acao PrepararS3`.

O LiveKit local usa sinalização em `127.0.0.1:53600` e mídia UDP em `127.0.0.1:53602`. Prepare o arquivo protegido `servicos/livekit/fixture-key.txt` na pasta de trabalho. Na sessão do Tonni, defina `Tonni__Media__Endpoint=ws://127.0.0.1:53600`, `Tonni__Media__Key=tonni-local` e carregue o conteúdo desse arquivo em `Tonni__Media__Secret`. Para testar a mídia, abra um perfil dedicado do Chrome com `--allow-loopback-in-peer-connection` e `--user-data-dir` apontando para a pasta de trabalho. Na suíte automatizada, use `TONNI_TEST_MEDIA_LOOPBACK=1`.

Ao terminar, encerre o Tonni e use `infra/servicos-locais.ps1 -Trabalho <Trabalho> -Acao Parar` para parar os auxiliares da sessão. Antes de transferir uma instalação existente para outro S3, confira os objetos privados referenciados no MySQL. O backup SQL guarda as referências. Os arquivos ficam no armazenamento de objetos.

## Verificar

```powershell
dotnet build Tonni.sln --tl:off
dotnet test Tonni.sln --tl:off
node tests/browser.mjs
node infra/rastreabilidade.mjs
```

Os testes de integração usam as tabelas MySQL locais e revertem as transações de teste. Para provisionar somente a infraestrutura, configure a conexão administrativa e execute `node infra/start-local.mjs --infra-only`. O teste de navegador exige o servidor aberto e Chrome. Configure `TONNI_CHROME` se o executável estiver em outro caminho. O navegador usa apenas contas e dados fictícios.

## Referências do projeto

- [Matriz de rastreabilidade dos oito segmentos](docs/rastreabilidade/README.md)
- [Integração e homologação dos sete novos segmentos](docs/rastreabilidade/expansao.md)
- [Operação, backup e publicação](docs/operacao.md)
- [Autenticação, migração e verificação](docs/autenticacao.md)
- [Telas e cadastros dos segmentos](docs/cadastros-e-telas.md)
- [Cobertura e integrações](docs/cobertura.md)
- [Revisão da interface em português](docs/revisao-interface-pt-br.md)
- [Análises de concorrentes](Sistemas/Analises/README.md)
