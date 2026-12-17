# Referências sem rota candidata

Revisão de 15 de dezembro de 2026 · [Matriz de origem](../../../docs/rastreabilidade/expansao-inventario.md) · [Resultado da homologação](homologacao-conjunta.md)

Cada link abre a ficha levantada no sistema de origem. As três referências aparecem uma vez, agrupadas pela principal verificação proposta. Um mesmo fluxo pode incluir várias telas. As classificações orientam a análise e não retiram referências da matriz.

| Módulo | Fluxo ou acesso | Dados externos ou equipamentos | Aplicabilidade | Ajuda e documentação | Total |
|---|---:|---:|---:|---:|---:|
| Logística | 0 | 0 | 0 | 0 | 0 |
| Advocacia | 0 | 2 | 0 | 1 | 3 |
| Contabilidade | 0 | 0 | 0 | 0 | 0 |
| Recarga de veículos | 0 | 0 | 0 | 0 | 0 |
| Busca de editais | 0 | 0 | 0 | 0 | 0 |
| Videoconferência | 0 | 0 | 0 | 0 | 0 |
| Óticas | 0 | 0 | 0 | 0 | 0 |
| **Total** | 0 | 2 | 0 | 1 | 3 |

## Como tratar as pendências

1. Começar pelos fluxos com efeito em estoque, cobrança ou acesso de terceiros. Conferir os campos, a autorização, o resultado persistido e o cancelamento antes de vincular uma rota.
2. Nas integrações, registrar a origem dos dados e o comportamento diante de indisponibilidade. Usar serviços de homologação e dispositivos de teste.
3. Separar o cálculo e a consulta locais de operações que exigem autorização de um emissor fiscal. Conferir as diferenças de escopo também nas telas já vinculadas.
4. Separar a explicação de procedimentos locais da análise de documentos ou dúvidas jurídicas por serviços de IA.

## Logística

As 246 referências têm rotas candidatas. As novas páginas de CT-e e MDF-e cobrem a conferência local e o registro de retornos informados. Confira as [limitações e evidências](homologacao-conjunta.md#documentos-de-transporte) antes de planejar a homologação externa. O Core não envia solicitações de autorização, inutilização, encerramento ou cancelamento fiscal para esses documentos.

## Advocacia

| Revisão | Origem e referências | Próxima verificação |
|---|---|---|
| Dados externos ou equipamentos | **Painel Adv** · [S-12 Pesquisar Terceiros](<../../../Sistemas/Analises/advocacia/painel-adv/analise.md#s-12-pesquisar-terceiros>) · [S-23 Pesquisar Terceiros · Veículos](<../../../Sistemas/Analises/advocacia/painel-adv/analise.md#s-23-pesquisar-terceiros-veiculos>) | Confirmar fonte autorizada e permissões para consultas de terceiros e veículos. |
| Ajuda e documentação | **Painel Adv** · [S-13 Dúvidas](<../../../Sistemas/Analises/advocacia/painel-adv/analise.md#s-13-duvidas>) | A origem usa um assistente de IA com contexto de cliente e processo, transcrição e análise de anexos. Definir provedor, política de sigilo e revisão das respostas antes de habilitar o envio. |

O cadastro e a consulta de notas, a configuração do emitente e os rascunhos para envio ao contador estão disponíveis. Continuam fora do aceite a transmissão fiscal, a instalação de certificados e o envio automático de mensagens.

### Verificações necessárias em Advocacia

**S-12 · Terceiros.** O [DataJud](https://datajud-wiki.cnj.jus.br/api-publica/) fornece metadados e resguarda os dados das partes. A [documentação de homologação do DJEN](https://hcomunicaapi.cnj.jus.br/swagger/index.html) respondeu com HTTP 403 nesta rodada. Não houve consulta por pessoa. Em uma fonte habilitada, separar busca por nome, CPF ou CNPJ e OAB com UF. Verificar homônimos, resultado vazio, duplicidade, indisponibilidade e isolamento por escritório. Comparar os resultados com o exemplo autorizado pela fonte.

**S-23 · Veículos.** No fluxo de [acesso da Senatran](https://www.gov.br/transportes/pt-br/assuntos/transito/senatran/como-funciona-o-acesso-aos-dados-da-senatran), o serviço e a finalidade devem constar na autorização. Com um ambiente de teste habilitado, escolher o processo, recuperar o cliente, conferir o CPF ou CNPJ e validar a origem dos resultados. Testar a filtragem do histórico por cliente e a recusa de acesso em outra filial. O módulo de frota de Logística não representa os veículos de terceiros.

**S-13 · Dúvidas.** Verificar a conversa sem contexto, com cliente e com processo pertencente a esse cliente. A troca de cliente deve retirar o processo anterior. Usar anexos de teste, separando leitura de PDF ou texto, análise de imagens e transcrição de áudio. Verificar que uma indisponibilidade não produz uma resposta fictícia. Confirmar o provedor, as permissões sobre anexos e a revisão por pessoa autorizada antes de qualquer uso externo com material real.

## Contabilidade

As 140 referências têm rotas candidatas. A caixa fiscal, a emissão rápida e o assistente usam os dados da carteira. O registro de um retorno informado pelo escritório não substitui o protocolo do órgão emissor. A autorização externa, a validação contra os esquemas oficiais do ambiente de destino e a configuração das credenciais precisam de homologação própria.

## Recarga de veículos

As 50 referências têm rotas candidatas. A matriz registra as diferenças de escopo, incluindo serviços de pagamento, instalação de versões do aplicativo, comandos remotos e compatibilidade física com estações.

## Busca de editais

As 28 referências têm rotas candidatas. A consulta por identificador de sessão foi verificada contra a ata retornada pelo SIASGnet. As classificações de exclusividade e baixa concorrência vêm do Portal de Compras Públicas. Consulte os [testes e limites das integrações](homologacao-conjunta.md#consultas-de-editais).

## Videoconferência

As 31 referências têm rotas candidatas. A prévia aberta permite simular o ingresso. Apenas a área autenticada realiza chamadas. As credenciais do provedor continuam no servidor.

## Óticas

As 668 referências têm rotas candidatas. O tour bilíngue e as telas de planos e avaliação atendem à jornada de apresentação. A existência da rota não comprova equivalência integral de campos, regras comerciais ou integrações de cada fornecedor.
