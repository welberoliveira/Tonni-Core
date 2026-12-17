# Hesed Seg

## Acesso e escopo

- **Categoria** · Segurança eletrônica.
- **Conferência** · 27/11/2026.
- **Modalidade** · Teste gratuito · 3 dias. A página de planos associa o teste ao Max..
- **Acesso observado** · O sistema enviou o código por e-mail. O código é ocultado pelo conector do Gmail. A ativação depende do código informado pelo titular.
- **Perfil confirmado** · Entrada pública ou ativação.
- **Fontes oficiais** · [Entrada](https://seg.hesed.ia.br/criar) · [Oferta e funções anunciadas](https://hesedsolutions.com.br/seg.html).

## Inventário de telas

### P-01 · Criar minha conta · Hesed Seg

**Caminho** · [Abrir entrada oficial](https://seg.hesed.ia.br/criar).

**Seções visíveis** · Crie sua conta em 1 minuto 🚀.

**Ações e controles visíveis** · Criar minha conta grátis.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Ex.: Alpha Monitoramento | text | Indicado como obrigatório | Limite indicado de 120 caracteres |
| Ex.: João Silva | text | Indicado como obrigatório | Limite indicado de 120 caracteres |
| WhatsApp (com DDD) | text | Indicado como obrigatório | Limite indicado de 30 caracteres |
| Plano | select-one | A confirmar | Start — R$ 199, Pro — R$ 349, Max — R$ 599 |
| voce@email.com | email | Indicado como obrigatório | Limite indicado de 190 caracteres |

[Captura da tela](capturas/entrada-publica.png)

### P-02 · Confirme seu e-mail · Hesed

**Seções visíveis** · Confirme seu e-mail.

**Ações e controles visíveis** · Confirmar e criar minha loja · Reenviar código.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Código de confirmação | text | Indicado como obrigatório | Exemplo no campo 000000 · Limite indicado de 6 caracteres |

### Interfaces internas

**Bloqueado.** O sistema enviou o código por e-mail. O código é ocultado pelo conector do Gmail. A ativação depende do código informado pelo titular.

Validar no painel os menus, perfis, formulários e estados das funções indicadas abaixo.

## Funções e fluxos combinados

A oferta descreve clientes e unidades, ocorrências, contratos, atendimento e ordens de serviço.

**Fluxo investigado** · Unidade monitorada → ocorrência → atendimento → histórico.

**Procedimento e verificações** · Registre ocorrência fictícia de uma unidade de teste e verifique se o painel permite convertê-la ou correlacioná-la com atendimento. Confira a trilha no histórico e os papéis que veem cada etapa.

**Resultado** · A sequência ainda precisa ser verificada com registros de teste. A descrição acima registra o procedimento a confirmar.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Cliente → unidade → eventos | Conta ativada e unidade registrada | Confira se o identificador da unidade aparece na abertura da ocorrência e no histórico do cliente. | Fluxo pendente de ativação. |
| Ocorrência → atendimento → encerramento | Ocorrência em aberto e operador habilitado | Verifique os estados disponíveis, os campos de encaminhamento e a informação exigida para fechar a ocorrência. | Fluxo pendente de ativação. |

## Pendências de cobertura

- O sistema enviou o código por e-mail. O código é ocultado pelo conector do Gmail. A ativação depende do código informado pelo titular.
- Validar as transições e seus efeitos no módulo de destino assim que o perfil permitir a gravação de dados fictícios.
- As funções anunciadas acima ainda precisam de confirmação no painel do fornecedor.
