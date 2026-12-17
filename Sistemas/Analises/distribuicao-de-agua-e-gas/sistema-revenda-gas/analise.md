# Sistema Revenda Gás

## Acesso e escopo

- **Categoria** · Distribuição de água e gás.
- **Conferência** · 27/11/2026.
- **Modalidade** · Teste gratuito · 7 dias. A equipe libera o acesso e chama no WhatsApp..
- **Acesso observado** · Foi acionado o envio do formulário de teste com autorização. A interface permaneceu em Enviando. O recebimento e o acesso ainda aguardam confirmação.
- **Perfil confirmado** · Entrada pública ou ativação.
- **Fontes oficiais** · [Entrada](https://www.revendagas.com/).

## Inventário de telas

### P-01 · Sistema Revenda Gás — Gestão completa pra distribuidora de gás e água

**Caminho** · [Abrir entrada oficial](https://www.revendagas.com/).

**Seções visíveis** · Sua distribuidora rodando com um clique — do pedido até a entrega. · Tudo que sua distribuidora precisa, sem complicação · Do pedido à entrega, em 5 passos · Localização nunca mais é um problema · Preço certo pra cada tipo de venda · Lucro de verdade, sem planilha · Cada um vê só o que precisa · Planos que cabem na sua operação · Perguntas frequentes · Pronto pra organizar sua distribuidora?.

**Ações e controles visíveis** · Teste Grátis · Testar grátis agora · Testar grátis · Preciso instalar algum programa? + · Funciona bem no celular do entregador? + · Meus dados ficam seguros? + · Como funciona o teste grátis? + · Tem taxa de adesão ou cobrança pra fazer upgrade? + · Vendo a prazo, como funciona o controle? + · Preciso saber mexer em sistema? +.

A captura desta tela não expôs campos editáveis ou filtros identificáveis.

[Captura da tela](capturas/entrada-publica.png)

### Interfaces internas

**Bloqueado.** Foi acionado o envio do formulário de teste com autorização. A interface permaneceu em Enviando. O recebimento e o acesso ainda aguardam confirmação.

Validar no painel os menus, perfis, formulários e estados das funções indicadas abaixo.

## Funções e fluxos combinados

A oferta descreve pedido, papéis de entrega, estoque, vasilhames, financeiro e histórico.

**Fluxo investigado** · Pedido → entrega → retorno de vasilhame → financeiro.

**Procedimento e verificações** · Lance pedido interno fictício, associe a papel de entregador de teste, confirme devolução do casco e compare o saldo de estoque e financeiro. Observe se o papel de entrega enxerga só os dados operacionais.

**Resultado** · A sequência ainda precisa ser verificada com registros de teste. A descrição acima registra o procedimento a confirmar.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Produto e cliente → pedido → rota | Cadastro de produto, cliente e endereço | Confira localização, estoque e criação da entrega vinculada ao pedido. | Fluxo descrito pelo fornecedor. |
| Entrega → casco → recebimento | Pedido fictício atribuído a entregador | Valide baixa de estoque, retorno de vasilhame e efeito no fechamento por forma de pagamento. | Fluxo pendente de liberação. |

## Pendências de cobertura

- Foi acionado o envio do formulário de teste com autorização. A interface permaneceu em Enviando. O recebimento e o acesso ainda aguardam confirmação.
- Validar as transições e seus efeitos no módulo de destino assim que o perfil permitir a gravação de dados fictícios.
- As funções anunciadas acima ainda precisam de confirmação no painel do fornecedor.
