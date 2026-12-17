# Sisloca

## Acesso e escopo

- **Categoria** · Locação de equipamentos.
- **Conferência** · 27/11/2026.
- **Modalidade** · Teste gratuito · 14 dias..
- **Acesso observado** · A submissão foi interrompida na verificação antirobô. Aguardando conclusão do desafio pelo titular.
- **Perfil confirmado** · Entrada pública ou ativação.
- **Fontes oficiais** · [Entrada](https://www.sisloca.com.br/sistema/cadastro).

## Inventário de telas

### P-01 · Comece grátis · Sisloca

**Caminho** · [Abrir entrada oficial](https://www.sisloca.com.br/sistema/cadastro).

**Seções visíveis** · Seus dados · Sua empresa.

**Ações e controles visíveis** · Começar meu trial grátis.

| Campo ou controle | Tipo | Obrigatoriedade indicada | Formato ou opções visíveis |
|---|---|---|---|
| Seu nome | text | Indicado como obrigatório | A confirmar |
| E-mail | email | Indicado como obrigatório | A confirmar |
| Telefone | text | A confirmar | A confirmar |
| WhatsApp | text | A confirmar | A confirmar |
| Login desejado | text | Indicado como obrigatório | A confirmar |
| Senha | password | Indicado como obrigatório | A confirmar |
| Confirmar senha | password | Indicado como obrigatório | A confirmar |
| Nome da empresa | text | Indicado como obrigatório | A confirmar |
| Nome fantasia (opcional) | text | A confirmar | A confirmar |
| Tipo | select-one | A confirmar | Jurídica, Física |
| CPF/CNPJ (opcional — dá pra completar depois) | text | A confirmar | A confirmar |
| Li e aceito os termos Aceito os Termos de uso e a Política de privacidade. | checkbox | Indicado como obrigatório | A confirmar |

[Captura da tela](capturas/entrada-publica.png)

### Interfaces internas

**Bloqueado.** A submissão foi interrompida na verificação antirobô. Aguardando conclusão do desafio pelo titular.

Validar no painel os menus, perfis, formulários e estados das funções indicadas abaixo.

## Funções e fluxos combinados

O cadastro comprova teste, fluxos de dados do responsável e da empresa. A proposta é gestão de locações.

**Fluxo investigado** · Equipamento → contrato → retirada → devolução.

**Procedimento e verificações** · Prepare cliente fictício, equipamento e contrato. Confira a passagem da disponibilidade para retirada e devolução, comparando estado do contrato e do item.

**Resultado** · A sequência ainda precisa ser verificada com registros de teste. A descrição acima registra o procedimento a confirmar.

### Dependências entre telas e resultados

| Fluxo | Pré-requisito | Verificação | Estado do teste |
|---|---|---|---|
| Equipamento disponível → contrato | Cadastro de cliente e equipamento com estoque | Valide disponibilidade para a data, período, valores e contrato em prévia. | Fluxo pendente de CAPTCHA. |
| Contrato → retirada → devolução | Contrato fictício registrado | Confira status, cobrança de atraso e atualização de estoque após devolução. | Fluxo pendente de CAPTCHA. |

## Pendências de cobertura

- A submissão foi interrompida na verificação antirobô. Aguardando conclusão do desafio pelo titular.
- Validar as transições e seus efeitos no módulo de destino assim que o perfil permitir a gravação de dados fictícios.
- As funções anunciadas acima ainda precisam de confirmação no painel do fornecedor.
