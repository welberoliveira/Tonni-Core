# Consultas de Advocacia

As três páginas usam a filial selecionada em Advocacia. A [matriz de cobertura](expansao-inventario.md) identifica as fichas S-12, S-23 e S-13 do Painel Adv. O [ensaio no Chrome](../../outputs/homologacao-sete-modulos-2026-12-15/consultas-escritorio/homologacao-conjunta.md#consultas-de-advocacia) usa material fictício.

## Operação e permissões

| Página | Acesso na filial ativa | Como conferir |
|---|---|---|
| `/advocacia/pesquisas/terceiros` | Permissões de clientes e operações | Pesquise por parte do nome, CPF ou CNPJ válido, ou pelo número da OAB com UF. A busca interna percorre os dados da filial e considera o monitoramento aprovado. O nome pode ter homônimos. Confira a identificação e o processo. |
| `/advocacia/pesquisas/veiculos` | Administrador com as duas permissões | Escolha o processo e confira o cliente e o documento preenchidos. Registre a origem, a referência, a data e os pares de placa e modelo. Indique expressamente quando não houver veículos. Filtre o histórico por cliente. Para corrigir um retorno, retire o registro e faça outro, preservando a auditoria. |
| `/advocacia/escritorio/duvidas` | Administrador com as duas permissões | Prepare uma pergunta livre ou escolha primeiro o cliente e depois um de seus processos. Confira o resumo. Se usar um arquivo, revise o texto extraído antes de enviar a pergunta. A troca de contexto inicia outra conversa. |

### Fonte de terceiros e de veículos

A consulta à fonte exige administrador, configuração da filial e confirmação do envio. A busca interna e o registro de retornos conferidos estão disponíveis sem credenciais externas. Uma lista vazia é um resultado válido. Indisponibilidade, dados incompatíveis e divergência do identificador da requisição interrompem a operação.

A configuração de servidor usa `Tonni:Advocacia:Consultas:<GUID-da-filial>` com as chaves `Nome`, `Url` e `Token`. Use o GUID com hífens. A URL é fixa, HTTPS, sem credenciais, parâmetros ou fragmento. Configure o token pelo mecanismo de segredos do ambiente. Verifique a finalidade e as condições de uso com o responsável pela fonte antes de habilitar o acesso. As páginas não incluem uma assinatura de dados nem um conector oficial para tribunais ou para o cadastro nacional de veículos.

O contrato do adaptador de cada fornecedor usa POST em JSON com autenticação Bearer. O corpo leva `requestId`, `type`, `term` e `state`. Para `nome` use o texto, para `documento` e `veiculos` use os dígitos do CPF ou CNPJ e para `oab` use a inscrição normalizada e a UF. Só a inscrição usa UF. O número do processo e seus documentos ficam fora dessa requisição.

O retorno deve repetir `requestId` e fornecer uma `reference` de até 100 caracteres. A resposta aceita uma das duas listas, conforme o tipo de consulta.

| Tipo | Lista | Campos de cada item | Limite |
|---|---|---|---|
| Nome, documento ou OAB | `cases` | `number`, `court`, `relationship` | 150 processos |
| Veículos | `vehicles` | `plate`, `model` | 100 veículos sem repetir placas |

A consulta tem prazo de 20 segundos e limite de 256.000 bytes de resposta. O ensaio do contrato usa apenas um simulador de desenvolvimento em `127.0.0.1`. Para homologação externa, verificar os resultados com a fonte licenciada, confirmar o isolamento por filial e conferir também a ausência de dados, a indisponibilidade e as duplicidades.

## Assistente local opcional

Sem a configuração de modelos, a página informa a indisponibilidade do leitor. Não há envio automático para outro provedor. A instalação requer Windows x64 e Python 3.13 no ambiente testado. O [preparador](../../infra/advocacia-assistente/preparar.ps1) baixa os modelos com verificação SHA-256 e instala as dependências em um ambiente virtual. A execução usa a CPU e os arquivos locais de [Qwen2.5](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF), [faster-whisper](https://github.com/SYSTRAN/faster-whisper) e reconhecimento óptico de caracteres.

Execute os comandos no PowerShell 7 a partir da raiz do projeto. No exemplo, `$trabalho` é uma pasta de teste dedicada. Para uma instalação permanente, prepare o ambiente virtual diretamente no diretório definitivo do serviço, fora da área pública do site. Mantenha o diretório de trabalho separado dos modelos em uso.

```powershell
$trabalho = 'E:\Codex-Trabalho\Tonni Core\teste-assistente'
$leitor = Join-Path $trabalho 'assistente'
& ./infra/advocacia-assistente/preparar.ps1 -Diretorio $leitor -Trabalho $trabalho
& ./infra/advocacia-assistente/preparar.ps1 -Diretorio $leitor -Trabalho $trabalho -Verificar
$env:Tonni__Advocacia__AssistenteLocal__Diretorio = $leitor
```

Inicie a aplicação com a variável definida para o processo do servidor. A conta de execução precisa ler os modelos e executar o Python do ambiente virtual. O processo de inferência recebe o conteúdo pela entrada padrão. No Windows o leitor define o caminho de bibliotecas do sistema sem herdar o ambiente completo da aplicação.

- O resumo considera cliente, processo, classe, fase, tribunal e até três entradas recentes de cada grupo de agenda e publicações. A prévia permite revisar a seleção. O histórico protegido vincula usuário, filial e contexto, com até três pares de mensagens e validade renovada por 30 minutos. Mudanças na prévia exigem nova conferência.
- O arquivo passa pelas verificações da aplicação antes da leitura. O limite por envio é de 4 MiB. O leitor aceita TXT, DOCX e PDF de até dez páginas, além de JPG, JPEG, PNG, WEBP e GIF. A extração de imagens lê texto. Para o formato antigo DOC, converta uma cópia para DOCX ou PDF.
- A transcrição aceita até três minutos de áudio. Os formatos previstos são WAV, MP3, MPEG, M4A, AAC, OGG, FLAC e WEBM. O teste utilizou WAV com voz sintética em português.
- O limite da pergunta e do texto extraído é de 8.000 caracteres cada. Pergunta, contexto e histórico também precisam caber na janela do modelo. Se necessário, divida o conteúdo ou inicie uma conversa. O leitor processa um pedido por vez e informa quando está ocupado.
- O profissional deve conferir fatos, legislação, prazos e eventuais erros de leitura antes de aproveitar o rascunho. O ensaio não avalia a precisão jurídica geral do modelo.

## Como repetir a verificação

Com a solução compilada, as bases isoladas, o proxy e as variáveis de teste da [regressão conjunta](expansao.md) já preparados, execute na mesma sessão que configurou o leitor. O [gerador de arquivos](../../tests/local-assistant-fixtures.ps1) utiliza a voz local do Windows em português brasileiro e a fonte Arial. Use a mesma pasta de trabalho isolada da regressão para as cinco amostras. Se a pasta de testes for diferente de `$trabalho`, mantenha `TONNI_TEST_WORK` apontando para o local da regressão.

```powershell
$env:TONNI_TEST_WORK = $trabalho
$env:TONNI_TEST_RESEARCH = '1'
$env:TONNI_TEST_LAW_ONLY = '0'
& ./tests/local-assistant-fixtures.ps1
node tests/expansao-proxy-local.mjs --agenda-juridica
```

Os filtros .NET `FullyQualifiedName~ExpansionResearch` e `FullyQualifiedName~ExpansionAssistant` selecionam oito e seis testes, respectivamente. O ensaio do navegador deve registrar Terceiros, Veículos, Leitura e Dúvidas. A repetição conjunta exige também as demais amostras e configurações da regressão. Os arquivos fictícios não devem ser usados para uma consulta real.
