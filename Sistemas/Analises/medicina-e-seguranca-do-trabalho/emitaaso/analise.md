# Emitaaso

## Acesso e escopo

- **Categoria** · Medicina e segurança do trabalho.
- **Conferência** · 27/11/2026.
- **Modalidade** · Teste gratuito · 14 dias corridos..
- **Acesso observado** · O envio do cadastro redirecionou para uma página 404 do fornecedor. A criação da conta e o acesso ao painel ficaram sem confirmação.
- **Perfil confirmado** · Entrada pública ou ativação.
- **Fontes oficiais** · [Entrada](https://www.emitaaso.com.br/criar-conta) · [Oferta e funções anunciadas](https://www.emitaaso.com.br/?p=2413).

## Inventário de telas

### P-01 · Criar conta \| Teste grátis por 14 dias corridos \| Emitaaso

**Caminho** · [Abrir entrada oficial](https://www.emitaaso.com.br/criar-conta).

**Seções visíveis** · Simplifique a gestão da saúde ocupacional. · Crie sua conta gratuita · Controle sua privacidade.

**Ações e controles visíveis** · Criar conta gratuita · Minhas opções · Rejeitar · Aceitar · Open chat window.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Nome completo | text | Indicado como obrigatório | Limite indicado de 100 caracteres |
| E-mail | email | Indicado como obrigatório | A confirmar |
| Telefone / WhatsApp | tel | Indicado como obrigatório | Limite indicado de 100 caracteres |
| Nome da empresa | text | Indicado como obrigatório | Limite indicado de 100 caracteres |

[Captura da tela](capturas/entrada-publica.png)

### P-02 · 404 Not Found

**Seções visíveis** · Not Found.

A captura desta tela não expôs campos editáveis ou filtros identificáveis.

### Interfaces internas

**Bloqueado.** O envio do cadastro redirecionou para uma página 404 do fornecedor. A criação da conta e o acesso ao painel ficaram sem confirmação.

Validar no painel os menus, perfis, formulários e estados das funções indicadas abaixo.

## Funções e fluxos combinados

O formulário e o material de apresentação identificam ASO, audiometria, trabalhadores, eSocial e arquivos.

**Fluxo investigado** · Empresa → trabalhador → exame → ASO.

**Procedimento e verificações** · Associe empresa e trabalhador fictícios; verifique se o tipo de exame, resultado e aptidão alimentam o rascunho de ASO e são recuperáveis no histórico. Pare antes de assinatura ou transmissão.

**Resultado** · A sequência ainda precisa ser verificada com registros de teste. A descrição acima registra o procedimento a confirmar.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Trabalhador e exame → ASO | Empresa e trabalhador identificados | Confira os campos reaproveitados, os exames exigidos e a prévia do documento. | Fluxo pendente de acesso. |
| Vencimento → renovação do ASO | ASO de exemplo com data definida | Verifique se a lista sinaliza o vencimento e se a renovação reaproveita dados sem sobrescrever o documento anterior. | Hipótese para verificação no painel. |

## Pendências de cobertura

- O envio do cadastro redirecionou para uma página 404 do fornecedor. A criação da conta e o acesso ao painel ficaram sem confirmação.
- Validar as transições e seus efeitos no módulo de destino assim que o perfil permitir a gravação de dados fictícios.
- As funções anunciadas acima ainda precisam de confirmação no painel do fornecedor.
