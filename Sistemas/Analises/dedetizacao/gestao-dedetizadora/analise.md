# Gestão Dedetizadora

## Acesso e escopo

- **Categoria** · Dedetização.
- **Conferência** · 27/11/2026.
- **Modalidade** · Teste gratuito · 7 dias com todos os recursos liberados..
- **Acesso observado** · A etapa inicial apontou documento obrigatório. O cadastro com CNPJ foi submetido e a interface exibiu criação em andamento. O acesso ainda precisa de confirmação.
- **Perfil confirmado** · Entrada pública ou ativação.
- **Fontes oficiais** · [Entrada](https://gestaodedetizadora.com/auth?tab=signup) · [Oferta e funções anunciadas](https://gestaodedetizadora.com/).

## Inventário de telas

### P-01 · Entrar ou criar conta — Gestão Dedetizadora

**Caminho** · [Abrir entrada oficial](https://gestaodedetizadora.com/auth?tab=signup).

**Seções visíveis** · Gestão completa da sua dedetizadora em um só lugar. · Bem-vindo à Gestão Dedetizadora.

**Ações e controles visíveis** · Entrar · Criar conta · Dedetização / Controle de pragas · CNPJ · CPF · Mostrar senha · Criar minha conta.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Seu nome | text | Indicado como obrigatório | A confirmar |
| Nome da empresa | text | Indicado como obrigatório | A confirmar |
| Ramo de atuação | select-one | A confirmar | Dedetização / Controle de pragas, Limpeza de caixa d'água, Limpeza geral / pós-obra, Jardinagem / paisagismo, Tratamento de piscina, Ar-condicionado / refrigeração, Serviços elétricos, Serviços hidráulicos, Segurança / câmeras / alarmes, Outros |
| Tipo de documento | text | A confirmar | Exemplo no campo 00.000.000/0000-00 |
| E-mail | email | Indicado como obrigatório | A confirmar |
| Confirme o e-mail | email | Indicado como obrigatório | A confirmar |
| WhatsApp (com DDD) | tel | Indicado como obrigatório | A confirmar |
| Senha (mínimo 6 caracteres, com 1 letra maiúscula) | password | Indicado como obrigatório | A confirmar |

[Captura da tela](capturas/entrada-publica.png)

### Interfaces internas

**Bloqueado.** A etapa inicial apontou documento obrigatório. O cadastro com CNPJ foi submetido e a interface exibiu criação em andamento. O acesso ainda precisa de confirmação.

Validar no painel os menus, perfis, formulários e estados das funções indicadas abaixo.

## Funções e fluxos combinados

O cadastro público apresenta agenda, OS, certificados e gestão de serviços em campo.

**Fluxo investigado** · Contrato → visita → ordem de serviço → certificado.

**Procedimento e verificações** · Agrupe contrato e cliente fictícios; marque visita e confira como a execução da OS fornece os dados para o certificado de teste e para o histórico da visita.

**Resultado** · A sequência ainda precisa ser verificada com registros de teste. A descrição acima registra o procedimento a confirmar.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Cliente → contrato → visita | Cliente e periodicidade de exemplo | Confira se o contrato sugere ou registra visitas e se a agenda mantém o mesmo cliente e periodicidade. | Fluxo pendente de acesso. |
| Visita → OS → certificado | Visita existente com serviço atribuído | Valide campos de execução e a geração da prévia de certificado após concluir a ordem. | Fluxo pendente de acesso. |

## Pendências de cobertura

- A etapa inicial apontou documento obrigatório. O cadastro com CNPJ foi submetido e a interface exibiu criação em andamento. O acesso ainda precisa de confirmação.
- Validar as transições e seus efeitos no módulo de destino assim que o perfil permitir a gravação de dados fictícios.
- As funções anunciadas acima ainda precisam de confirmação no painel do fornecedor.
