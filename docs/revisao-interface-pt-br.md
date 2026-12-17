# Revisão da interface em português do Brasil

O levantamento cobre o catálogo público, as páginas dos oito segmentos, o suporte, o modo de campo, os documentos emitidos e as telas de autenticação do Keycloak.

| Área | Texto anterior ou mensagem de origem | Texto em português |
|---|---|---|
| Autenticação | Sign in to Tonni | Entrar em Tonni |
| Autenticação | Username or email | Nome de usuário ou e-mail |
| Autenticação | Password | Senha |
| Autenticação | Sign in | Entrar |
| Autenticação | Forgot password? | Esqueceu sua senha? |
| Autenticação | Register | Cadastre-se |
| Recuperação | Forgot Your Password? | Esqueceu sua senha? |
| Cadastro | First name, Last name, Confirm password | Primeiro nome, Sobrenome, Confirme a senha |
| Cadastro | Email | Endereço de email |
| Autenticação | Mensagens de validação e de credenciais do Keycloak | Traduções da interface em português do Brasil |
| Segurança Eletrônica | Visita e checklist | Visita e lista de verificação |
| Energia Solar | Lead e unidade consumidora | Potencial cliente e unidade consumidora |
| Modo de campo | Offline | Sem conexão |
| Modo de campo | Online | Conectado |
| Modo de campo | Offline ou serviço indisponível | Sem conexão ou serviço indisponível |
| Modo de campo | Mensagem interna de erro do navegador | Não foi possível registrar a etapa neste dispositivo. |
| Histórico e documento de operação | true / false | Sim / Não |
| Administração | Códigos de ação e resultado `ok` na auditoria | Ações por extenso e resultado “Concluído” |
| Páginas de erro | Mensagens genéricas do servidor | Mensagens em português adequadas à resposta |
| Relatórios | Exportar CSV | Exportar planilha (CSV) |

## Navegação e identificação dos registros

O link “Catálogo de sistemas” foi retirado do menu lateral. O catálogo é acessado pela página inicial do Tonni.

Os códigos das operações começam em `OP001` e os chamados começam em `CH001`. Cada segmento tem suas próprias sequências. Após `OP999` vem `OQ001` e após `CH999` vem `CI001`. Cada sequência suporta 65.535 números. É possível localizar um registro pelo código na lista da operação ou do suporte.

A atualização do esquema MySQL atribui códigos aos registros já gravados. As referências técnicas das operações, dos chamados e dos anexos continuam válidas. A auditoria exibe o nome da pessoa vinculada à filial no lugar do identificador interno.
