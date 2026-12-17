# FazPedidoPro

## Acesso e escopo

- **Categoria** · Distribuição de água e gás.
- **Conferência** · 27/11/2026.
- **Modalidade** · Teste gratuito · 30 dias ou 290 pedidos, o que ocorrer primeiro..
- **Acesso observado** · A conta de teste depende de concluir o login Google na aba de acesso.
- **Perfil confirmado** · Entrada pública ou ativação.
- **Fontes oficiais** · [Entrada](https://fazpedido.pro/login) · [Oferta e funções anunciadas](https://fazpedido.pro/).

## Inventário de telas

### P-01 · Área segura \| FazpedidoPro

**Caminho** · [Abrir entrada oficial](https://fazpedido.pro/login).

**Seções visíveis** · Tudo pronto para gerenciar e vender mais. · Acesse ou crie sua conta.

**Ações e controles visíveis** · Continuar com Google · Termos de Uso · Política de Privacidade.

A captura desta tela não expôs campos editáveis ou filtros identificáveis.

[Captura da tela](capturas/entrada-publica.png)

### Interfaces internas

**Bloqueado.** A conta de teste depende de concluir o login Google na aba de acesso.

Validar no painel os menus, perfis, formulários e estados das funções indicadas abaixo.

## Funções e fluxos combinados

O portal público indica entrada com Google, pedidos, vasilhames, estoque e venda a prazo.

**Fluxo investigado** · Configuração da distribuidora → pedido de teste → entrega → vasilhame e cobrança.

**Procedimento e verificações** · No primeiro acesso, configure a distribuidora autorizada com os valores do projeto. Use pedido interno fictício e confirme a relação entre despacho, vasilhame devolvido e lançamento a prazo.

**Resultado** · A sequência ainda precisa ser verificada com registros de teste. A descrição acima registra o procedimento a confirmar.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Preço e entrega → pedido | Configurações da distribuidora confirmadas | Use o galão de 20 L e a taxa autorizada. Confira subtotal, entrega e total antes de registrar o pedido fictício. | Fluxo pendente de login. |
| Pedido com troca → entrega → cobrança | Pedido fictício com modo de troca de casco | Compare estoque, casco pendente e saldo do cliente após registrar a entrega. | Fluxo pendente de login. |

## Pendências de cobertura

- A conta de teste depende de concluir o login Google na aba de acesso.
- Validar as transições e seus efeitos no módulo de destino assim que o perfil permitir a gravação de dados fictícios.
- As funções anunciadas acima ainda precisam de confirmação no painel do fornecedor.
