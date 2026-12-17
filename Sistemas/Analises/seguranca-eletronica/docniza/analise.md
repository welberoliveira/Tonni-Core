# Docniza

## Acesso e escopo

- **Categoria** · Segurança eletrônica.
- **Conferência** · 27/11/2026.
- **Modalidade** · Teste gratuito · 14 dias..
- **Acesso observado** · Conta criada, conforme e-mail de boas-vindas. O acesso ao painel retornou erro 500 do fornecedor.
- **Perfil confirmado** · Entrada pública ou ativação.
- **Fontes oficiais** · [Entrada](https://app.docniza.com.br/accounts/signup/) · [Oferta e funções anunciadas](https://docniza.com.br/seguranca-eletronica/).

## Inventário de telas

### P-01 · Login - Docniza

**Caminho** · [Abrir entrada oficial](https://app.docniza.com.br/accounts/signup/).

**Seções visíveis** · Acessar a Docniza · NAVEGAÇÃO · SOLUÇÕES POR SEGMENTO · CONTATO · LEGAL · Sua privacidade.

**Ações e controles visíveis** · Entrar com e-mail · Preferências de cookies · Recusar · Aceitar · Personalizar.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| E-mail | email | Indicado como obrigatório | A confirmar |
| Senha | password | Indicado como obrigatório | A confirmar |
| Manter conectado | checkbox | A confirmar | A confirmar |

[Captura da tela](capturas/entrada-publica.png)

### P-02 · Problema inesperado \| Docniza

**Seções visíveis** · Encontramos um problema.

**Ações e controles visíveis** · Voltar · Reportar problema.

A captura desta tela não expôs campos editáveis ou filtros identificáveis.

### Interfaces internas

**Bloqueado.** Conta criada, conforme e-mail de boas-vindas. O acesso ao painel retornou erro 500 do fornecedor.

Validar no painel os menus, perfis, formulários e estados das funções indicadas abaixo.

## Funções e fluxos combinados

Fornecedor apresenta clientes, orçamentos, agenda, ordens, estoque e financeiro de prestadores.

**Fluxo investigado** · Cliente → orçamento → agenda → ordem de serviço.

**Procedimento e verificações** · Crie cliente e orçamento fictícios e procure a passagem para agendamento ou OS. Compare o status e os dados vinculados em ordens e agenda; verifique a referência financeira em modo de teste.

**Resultado** · A sequência ainda precisa ser verificada com registros de teste. A descrição acima registra o procedimento a confirmar.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Cliente → orçamento → agenda | Cliente existente e itens do orçamento | Verifique se o agendamento parte do orçamento e quais campos são reaproveitados. | Painel bloqueado por erro 500. |
| Ordem → execução → histórico | Ordem liberada para o técnico | Confira estados, campos de execução e inclusão no histórico e na prévia do relatório. | Fluxo pendente de acesso. |

## Pendências de cobertura

- Conta criada, conforme e-mail de boas-vindas. O acesso ao painel retornou erro 500 do fornecedor.
- Validar as transições e seus efeitos no módulo de destino assim que o perfil permitir a gravação de dados fictícios.
- As funções anunciadas acima ainda precisam de confirmação no painel do fornecedor.
