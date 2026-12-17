# OpticHub

## Acesso e escopo

- **Categoria** · Óticas.
- **Conferência** · 01/12/2026.
- **Modalidade** · Teste com cadastro individual. Página comercial anuncia início sem cartão.
- **Acesso observado** · Apresentação, planos, recursos, cadastro e entrada pública verificados. A recuperação de senha redirecionou para uma página 404. Zero telas internas observadas.
- **Perfil confirmado** · Visitante. Perfil autenticado ainda pendente.
- **Fontes oficiais** · [Recursos](https://optichub.com.br/recursos) · [Planos](https://optichub.com.br/precos) · [Cadastro](https://app.optichub.com.br/register).

## Inventário de telas

Os rótulos seguem a interface observada. Obrigatoriedade indica a marca do formulário. Os demais campos ficam como **Não indicada** quando a interface não a declara. Valores de clientes e outros registros fictícios foram omitidos.

<a id="p-01"></a>

### P-01 · Apresentação comercial

**Caminho** · [Tela ou entrada da demonstração](https://optichub.com.br/).

**Ações e controles visíveis** · Começar gratuitamente · Ver demonstração · Consultar recursos · Consultar preços.

Catálogo descreve vendas, relacionamento, estoque, financeiro e automação.

<a id="p-02"></a>

### P-02 · Recursos

**Caminho** · [Tela ou entrada da demonstração](https://optichub.com.br/recursos).

**Ações e controles visíveis** · Começar teste · Consultar contato.

Fonte pública para o quadro de destinos documentados.

<a id="p-03"></a>

### P-03 · Preços e planos

**Caminho** · [Tela ou entrada da demonstração](https://optichub.com.br/precos).

**Ações e controles visíveis** · Começar Grátis · Testar 60 dias grátis · Falar com especialista · Comparar planos.

Básico R$ 197, Profissional R$ 297 e Premium R$ 397 por mês na página comercial. O cadastro também exibe Premium 250 a R$ 250 por mês. A página comercial anuncia 60 dias, e o cadastro informa 14.

<a id="p-04"></a>

### P-04 · Criar Conta

**Caminho** · [Tela ou entrada da demonstração](https://app.optichub.com.br/register).

**Ações e controles visíveis** · Criar Conta e Começar Teste Grátis · Fazer login · Termos de Serviço · Contrato de Prestação de Serviços.

O cadastro exibe o aviso de 14 dias. A interface exibe aceite contratual na última etapa.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Seu Nome Completo | texto | Indicada como obrigatória | — |
| Seu Email | e-mail | Indicada como obrigatória | — |
| Nome da Sua Ótica | texto | Indicada como obrigatória | — |
| Telefone (Opcional) | telefone | Não indicada | Opcional indicado |
| Escolha seu Plano | seleção | Não indicada | Básico / Premium 250 / Profissional / Premium |
| Senha | senha | Indicada como obrigatória | Mínimo 8 caracteres |
| Confirmar Senha | senha | Indicada como obrigatória | — |
| Li e aceito os Termos de Serviço e o Contrato de Prestação de Serviços | checkbox | Não indicada | — |

<a id="p-05"></a>

### P-05 · Acesse sua conta

**Caminho** · [Tela ou entrada da demonstração](https://app.optichub.com.br/).

**Ações e controles visíveis** · Entrar · Esqueceu a senha? · Cadastre-se gratuitamente.

Acesso por e-mail e senha.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Email | e-mail | Não indicada | — |
| Senha | senha | Não indicada | — |

<a id="p-06"></a>

### P-06 · Esqueceu a senha? · 404

**Caminho** · [Tela ou entrada da demonstração](https://app.optichub.com.br/forgot-password).

**Ações e controles visíveis** · Voltar ao Início.

O link exibido na entrada levou a uma página 404 durante a sessão.

## Destinos e recursos documentados

| ID | Destino ou recurso | Campos e comportamento descritos | Evidência |
|---|---|---|---|
| <a id="d-01"></a>D-01 | Clientes / CRM | Histórico de compras e receitas, múltiplos e-mails/telefones e QR Code. A interface interna e a distinção dos campos por plano ficam pendentes. | [Recursos](https://optichub.com.br/recursos) |
| <a id="d-02"></a>D-02 | Receitas e ordem de serviço | A oferta lista receita digitalizada e OS específica para ótica. Campos por olho, permissões, etapas e validação de status precisam de sessão ativa. | [Planos](https://optichub.com.br/precos) |
| <a id="d-03"></a>D-03 | Vendas e PDV | PDV, carnês, formas de pagamento e comissão. Dependências com OS, caixa e emissão fiscal exigem conferência funcional. | [Recursos](https://optichub.com.br/recursos) |
| <a id="d-04"></a>D-04 | Produtos, estoque e inventário | Entrada com política de custo/preço, contagem física, ajustes transacionais, alertas de mínimo, categorias, marcas, NCM e CEST. | [Recursos](https://optichub.com.br/recursos) |
| <a id="d-05"></a>D-05 | Financeiro e relatórios | Contas a pagar recorrentes, fechamento de caixa, relatórios e painéis. Documentos, filtros e ações só podem ser conferidos na conta ativa. | [Recursos](https://optichub.com.br/recursos) |
| <a id="d-06"></a>D-06 | Usuários, lojas e permissão | A oferta descreve múltiplos usuários/lojas e controle de acesso em planos selecionados. | [Planos](https://optichub.com.br/precos) |
| <a id="d-07"></a>D-07 | Emissão fiscal e API | NF-e/NFC-e e API indicadas para plano Premium. Certificado, empresa e regras de homologação não foram inspecionados. | [Planos](https://optichub.com.br/precos) |
| <a id="d-08"></a>D-08 | Marketing e WhatsApp | A oferta lista Instagram Analytics, geração de conteúdo, resposta a avaliações e mensagens/lembretes. Os vínculos a canais e as autorizações de integração permanecem pendentes. | [Recursos](https://optichub.com.br/recursos) |

## Funções e fluxos combinados

- **Cadastro → escolha de plano → aceite → ativação.** Nome, e-mail, nome da ótica, senha e confirmação aparecem como obrigatórios no formulário inicial. Telefone é explicitamente opcional nessa etapa. A conta depende do aceite contratual. Os passos pós-cadastro não foram observados.

- **Cliente → receita → OS → venda, estoque e financeiro.** A oferta lista os módulos necessários. Sequência, baixa, valor residual e vinculação da receita são itens a verificar na conta ativa.

- **Receita e CRM → lembretes / WhatsApp.** O fornecedor anuncia lembretes de receitas vencidas e mensagens. Plano, canal e seleção de destinatários precisam de confirmação no painel.

## Pendências de cobertura

- Sem sessão ativa, o inventário cobre telas públicas. Recursos internos ficam identificados como documentação oficial.
- Aceite do contrato, criação da conta e envio externo não foram executados. A duração efetiva do teste fica pendente de confirmação após a ativação.
- A proposta comercial inclui planos e meios de contato diferentes conforme a página. O relato preserva os dois valores de duração observados.
