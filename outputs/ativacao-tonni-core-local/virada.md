# Virada local dos sete módulos do Tonni Core

Em 15 de dezembro de 2026, a virada reuniu Logística, Advocacia, Contabilidade, Recarga de Veículos, Busca de Editais, Videoconferência Corporativa e Óticas aos oito módulos originais. O catálogo de homologação está disponível na máquina local. [Abrir Tonni Core](http://localhost:5100/)

## Banco e acessos

- O MySQL `127.0.0.1:3306/tonni_core` chegou a 15 módulos e 1.156 tabelas. Os sete módulos novos registraram a versão 15, dois grupos fictícios e três credenciais de demonstração cada.
- Antes da abertura do catálogo, foram comparadas as 791 tabelas legadas e as concessões das 16 contas originais. As somas e as concessões coincidiram com o backup. As 16 filas legadas estavam sem pendências e a conta administrativa temporária foi removida.
- O backup está na pasta protegida `E:\Codex-Trabalho\Tonni Core\virada-tonni-core-local\backup`. O SQL tem 5.152.992 bytes e SHA-256 `B493B6C01D1BF672F232030C672FCCFC882365EE49DB99931491B11FD77233D8`. O manifesto cobre 15 arquivos do backup, incluindo a configuração, as chaves e as concessões originais.
- A senha de `admin` para os sete módulos novos fica em `instancia/acessos-demonstracao.txt` na pasta protegida da tarefa. Os acessos originais estão em `.tonni-local/acessos-segmentos.txt`.

## Ambiente em execução

- O proxy, o catálogo, as 15 aplicações web e os 15 workers foram iniciados juntos. O proxy e as instâncias web escutam em `127.0.0.1`. Os serviços locais incluem SeaweedFS para S3, ClamAV, Mailpit e LiveKit.
- O SeaweedFS começou com um volume novo em `auxiliares/s3`. Os 72 anexos antigos foram tratados como descartáveis conforme autorizado. Chamados que apontavam para o armazenamento anterior podem exibir anexos indisponíveis.
- Para áudio e vídeo, o LiveKit usa candidatos WebRTC de loopback. O navegador precisa do perfil dedicado descrito no guia. [Guia de execução local](../../README.md#homologação-dos-sete-módulos-adicionais)

## Verificações após a virada

- Os 15 módulos retornaram HTTP 200 nas rotas de saúde e login. A validação autenticou as 15 contas administrativas locais, selecionou a filial e abriu os 15 painéis.
- A primeira abertura de anexos retornou 404 apesar da gravação. A inicialização foi corrigida para preparar os 15 buckets e confirmar a leitura de seus metadados. O reinício dos auxiliares recarregou o mesmo volume e permitiu ler também os quatro arquivos enviados antes da correção. O catálogo e o MySQL permaneceram ativos. [Leitura de metadados no SeaweedFS 4.00](https://raw.githubusercontent.com/seaweedfs/seaweedfs/4.00/weed/s3api/s3api_object_handlers.go)
- Em Logística e Extintores, o Tonni recusou conteúdo incompatível, verificou com ClamAV dois novos PNGs e devolveu os mesmos bytes na prévia e no download. A abertura direta pelo Tonni exigiu autenticação. [Chamado em Logística](http://localhost:5100/logistica/chamados/5d727efc-2347-4747-9237-d6646a150685) · [Chamado em Extintores](http://localhost:5100/extintores/chamados/583c3a23-ba93-4018-a77a-7731ce75bc8c)
- O worker de Logística entregou o e-mail fictício de recuperação ao Mailpit. [Caixa de desenvolvimento](http://localhost:58125/)

## Arquivos de trabalho

A pasta em E: contém o volume novo, a sessão em execução, o backup e os registros de validação. O iniciador usa a compilação da homologação anterior em E:. A troca atômica da configuração de conexões usou um arquivo temporário ao lado do destino em `.tonni-local`, no mesmo volume de disco exigido pela operação. Esse arquivo foi removido na publicação. As duas respostas temporárias do diagnóstico S3 também foram removidas. Os arquivos da sessão e do volume devem ser preservados enquanto o Tonni estiver rodando ou enquanto os novos anexos forem necessários. O backup e os registros sustentam a recuperação da virada.
