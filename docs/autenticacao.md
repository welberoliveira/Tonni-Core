# Autenticação do Tonni

Cada segmento tem sua entrada em `/{segmento}/login`. A credencial aponta para o identificador interno de conta que também identifica o autor de chamados, os vínculos e as permissões. O contexto da empresa e da filial é resolvido a cada requisição. A API web usa a mesma sessão e exige proteção contra falsificação de solicitações em gravações.

A configuração padrão de todos os segmentos usa apenas usuário e senha. A permissão clínica continua sendo exigida para acesso a prontuários de SST.

A opção `Tonni__TwoFactorEnabled=true` reativa a verificação em duas etapas na instância configurada. Nesse modo, administradores, equipe de suporte e titulares de permissão clínica configuram um aplicativo autenticador no primeiro acesso. O acesso a prontuários exige uma verificação feita nos últimos 15 minutos, renovável em **Segurança da conta**. Os códigos de recuperação são exibidos após a configuração e cada um pode ser usado uma vez.

### Primeira autorização clínica da filial ou recuperação

As novas concessões de SST usam `/sst/permissoes-clinicas`. A migração 22 preserva as concessões anteriores. Um administrador com permissão clínica pode documentar um titular anterior pela tela dedicada. A vigência e a credencial verificadas passam a valer para aquela conta após a confirmação.

Quando a filial estiver sem administrador com acesso clínico vigente, o operador da implantação pode provisionar outro administrador ativo da mesma filial. Confirme a identidade da conta e a credencial profissional antes de executar. Use um arquivo JSON local com as propriedades `company`, `branch`, `validator`, `account`, `professional`, `scope` e `expiresOn`. Os cinco primeiros valores identificam empresa, filial, conta do administrador validador, conta do administrador titular e ficha do profissional. Informe `expiresOn` no formato `AAAA-MM-DD`. O comando usa `TONNI_PRODUCT=sst`, a conexão administrativa em `TONNI_MIGRATION_DATABASE` e o caminho do JSON em `TONNI_SST_INITIAL_GRANT_FILE`.

```powershell
dotnet 'C:/caminho/do/artefato/Tonni.Worker.dll' --autorizacao-clinica-inicial
```

O comando verifica a filial, os dois vínculos administrativos e a credencial antes de gravar a concessão. A implantação registra o administrador validador, a vigência e a decisão na auditoria.

## Perfil, sessões e notificações

Em `/{segmento}/conta/perfil`, a pessoa pode atualizar nome de exibição, telefone e unidade preferida. Ao iniciar uma nova sessão, o Tonni descarta a seleção de empresa e filial da sessão anterior. A unidade preferida vale até a próxima seleção no navegador, depois de conferir o vínculo ativo da conta. O idioma da interface é português do Brasil.

**Alterar e-mail de acesso** solicita a senha atual e envia ao novo endereço um link válido por 30 minutos. A confirmação exige autenticação na mesma conta e no mesmo segmento. O endereço confirmado passa a valer para acesso, recuperação e convites. As sessões anteriores são encerradas e o usuário entra novamente com o novo endereço ou seu nome de usuário.

Em `/{segmento}/conta/seguranca`, a pessoa consulta a sessão atual e as outras sessões da própria conta, com navegador, dispositivo, último acesso e situação. O encerramento de outra sessão é aplicado na próxima requisição feita por ela. A rota anterior `/{segmento}/conta` continua disponível.

Em `/{segmento}/notificacoes`, os avisos dos últimos 90 dias levam à aprovação, à ordem ou ao chamado de origem. O filtro e as marcações **Lida** são individuais por conta e filial. A lista respeita as permissões atuais e a situação da origem.

A migração acrescenta `preferencia_usuario`, `aviso_leitura` e a identificação resumida do dispositivo em `sessao`. As versões são 22 em Extintores, 15 em Segurança Eletrônica e 12 nos demais segmentos.

## Preparar o ambiente local

1. Configure `TONNI_LOCAL_MYSQL` com a conexão administrativa da instalação de desenvolvimento e execute `node infra/start-local.mjs --infra-only` para provisionar o banco e atualizar as concessões.
2. Para as contas fictícias, configure `TONNI_MIGRATION_DATABASE` com o banco de desenvolvimento, `TONNI_PRODUCT` com o segmento e as senhas locais em `TONNI_DEMO_ADMIN_PASSWORD` e `TONNI_DEMO_TEAM_PASSWORD`. Execute `dotnet src/Tonni.Worker/bin/Debug/net10.0/Tonni.Worker.dll --identidades-demo --identidades-status` por segmento. O comando identifica as contas fictícias pelo identificador original e preserva credenciais existentes.
3. Execute `node infra/start-local.mjs`. Abra [o Tonni local](http://localhost:5100/). Os arquivos de e-mail de desenvolvimento ficam em `.tonni-local/email/{segmento}`.

## Migrar um segmento com contas existentes

1. Guarde cópias protegidas do banco, das chaves, dos artefatos anteriores e dos dados do provedor antigo. Restrinja os arquivos às contas operacionais responsáveis pela migração.
2. Execute o Worker com `--migrate`, definindo `TONNI_MIGRATION_DATABASE` e `TONNI_PRODUCT`. A versão 3 acrescenta as tabelas de autenticação e preserva os identificadores existentes.
3. Gere um manifesto protegido, com uma entrada para cada identidade verificada no provedor antigo. Os campos são `issuer`, `subject`, `login`, `email`, `emailVerified` e `support`. Revise explicitamente a concessão de suporte. Execute `--identidades-importar --identidades-status` com `TONNI_IDENTITY_MANIFEST` apontando para o manifesto e `TONNI_LEGACY_ISSUER` apontando para o emissor daquele segmento. Identidades ambíguas, sem e-mail verificado ou sem conta correspondente entram na contagem de revisão.
4. O acesso de transição fica em `tools/Tonni.IdentityTransition`. Publique a ferramenta temporariamente em uma origem separada. Configure `Transition__Product`, `Transition__Issuer`, `Transition__ClientId`, `Transition__ClientSecret`, `Transition__TonniOrigin`, `Transition__Database`, `Transition__KeyDirectory`, `Transition__ProxyAddress` e `Transition__PrivilegedAcr`. Cadastre o retorno `/signin-oidc` apenas no cliente temporário. O nível informado em `PrivilegedAcr` deve corresponder ao fluxo com o segundo fator já homologado no provedor antigo. A ação Definir senha do Tonni confere a identidade de origem e concede um código curto de ativação.
5. Para pessoas que ainda precisarem de ativação, forneça o fluxo Recuperar acesso. Ele envia o link ao e-mail previamente confirmado. Use `--identidades-status` para confirmar cobertura administrativa antes da virada e conferir a conciliação.
6. Troque o destino do proxy pelo artefato novo do segmento e teste a entrada. Para reverter durante o piloto, reative o artefato e a configuração anteriores com as mesmas tabelas operacionais. As contas criadas depois da troca precisam ser conciliadas com o provedor anterior caso a reversão exija seu acesso. Ao encerrar a transição, retire a ferramenta temporária e desligue o provedor antigo.

## Contas de serviço e VPS

Para as tabelas com prefixo do segmento, a aplicação recebe `SELECT, INSERT, UPDATE` em `credencial`, `sessao`, `limite_acesso` e `preferencia_usuario`, `SELECT, INSERT` em `aviso_leitura`, `SELECT, INSERT, UPDATE, DELETE` em `codigo_acesso` e `INSERT` em `auditoria_acesso` e `fila_acesso`. O worker recebe `SELECT, UPDATE` em `fila_acesso` e `SELECT, DELETE` em `codigo_acesso`, `sessao` e `limite_acesso`. Preserve as concessões operacionais existentes.

Na VPS, publique as rotas atrás do proxy HTTPS e mantenha a origem pública no Tonni. Persista as chaves com proteção de sistema de arquivos, acesso restrito à web e ao worker do respectivo segmento e cópia de segurança cifrada. Inclua as chaves no teste de restauração para recuperar os segredos protegidos do segundo fator e as mensagens pendentes. Configure o provedor transacional com TLS e valide convite, recuperação e entrega no Droplet.

No proxy, registre o caminho das páginas de autenticação sem a cadeia de consulta. Links de convite, redefinição e confirmação de e-mail carregam um código de acesso.

Os consumidores de navegador usam cookies e proteção contra falsificação de solicitações. O inventário do código encontrou o uso de credenciais de sessão no JavaScript e nos fluxos de campo. Confirme consumidores externos no ambiente que será publicado. A emissão de tokens para aplicativos nativos tem implementação própria a ser definida.

## Executar a verificação isolada

1. Compile com `dotnet build Tonni.sln --artifacts-path .tonni-local/build-auth --tl:off`.
2. Crie um esquema vazio com prefixo `tonni_qa_`. Para cada segmento, configure `TONNI_PRODUCT` e `TONNI_MIGRATION_DATABASE` e execute o Worker do artefato com `--fixtures --identidades-demo`. Defina as senhas fictícias esperadas pelo teste em `TONNI_DEMO_ADMIN_PASSWORD` e `TONNI_DEMO_TEAM_PASSWORD`.
3. Aponte `TONNI_QA_AUTH_DATABASE` para esse esquema e inicie `node tests/auth-host.mjs`. Configure `TONNI_QA_EMAIL` com a pasta de coleta do host, por padrão `.tonni-local/qa-auth-mail`.
   Para testar com as concessões da conta web, passe `TONNI_QA_WEB_DATABASES` como um objeto JSON com a conexão de teste de cada segmento a verificar. O host valida que cada conexão aponta para o mesmo esquema `tonni_qa_` e continua usando a conexão padrão para os segmentos sem configuração específica.
4. Em outro terminal, execute `node tests/auth-http.mjs`. Use `TONNI_QA_SEGMENTS` para selecionar os segmentos. O teste cria registros no esquema isolado.
5. Para o teste no navegador, configure `TONNI_BROWSER_ORIGIN=http://localhost:5200` e execute `node tests/browser.mjs`. O host isolado fornece armazenamento de teste em memória para os anexos. Para testar com a verificação em duas etapas ativa, use contas fictícias ainda sem segundo fator e defina `TONNI_QA_TWO_FACTOR=true` no host e nos processos de teste.
   Defina `TONNI_BROWSER_PROFILE_ROOT` se precisar criar os perfis temporários do teste em outro disco. Se compilar fora de `.tonni-local/build-auth`, aponte `TONNI_QA_BUILD` para a mesma pasta de artefatos usada na compilação.

Use um esquema `tonni_qa_` novo para a regressão quando a base de teste acumular mais de 10.000 eventos de auditoria. O roteiro exercita a exportação completa e o sistema limita cada exportação a 10.000 eventos. O provisionamento com `--fixtures --identidades-demo` recria o cenário fictício.

Para verificar o vencimento de uma autorização com a sessão aberta em `node tests/crud-http.mjs`, aponte `TONNI_QA_CLINICAL_SCHEMA` para o esquema `tonni_qa_` servido pelo host. Use `TONNI_QA_CLINICAL_MYSQL` para indicar o executável MySQL e configure `MYSQL_PWD` para a conta administrativa de teste. Para verificar também a recuperação auditada pelo comando do Worker, aponte `TONNI_QA_CLINICAL_WORKER_DLL` para o artefato e `TONNI_MIGRATION_DATABASE` para o mesmo esquema de teste.

## Relatório da migração local

| Segmento | Contas migradas | Empresas com administrador | Contas pendentes |
|---|---:|---:|---:|
| Extintores | 3 | 2 de 2 | 0 |
| Medicina e SST | 4 | 2 de 2 | 0 |
| Climatização | 3 | 2 de 2 | 0 |
| Segurança Eletrônica | 3 | 2 de 2 | 0 |
| Dedetização | 3 | 2 de 2 | 0 |
| Água e Gás | 3 | 2 de 2 | 0 |
| Energia Solar | 3 | 2 de 2 | 0 |
| Locação | 3 | 2 de 2 | 0 |

Os testes de autenticação usaram MySQL real e um esquema isolado. A coleta de e-mail e o armazenamento de anexos de teste ocorreram localmente. Para publicar na VPS, ainda é preciso homologar o proxy HTTPS, o provedor de e-mail, a restauração e, se houver contas legadas a migrar, o cliente temporário de transição.
