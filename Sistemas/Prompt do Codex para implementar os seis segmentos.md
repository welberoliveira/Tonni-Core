# Prompt para implementar os seis segmentos do Tonni Core

Implemente no projeto Tonni Core seis novos produtos navegáveis em **HTML, CSS e JavaScript nativos**. Os segmentos são logística, advocacia, contabilidade, recarga de veículos elétricos, busca de editais e videoconferência corporativa. Use o plano e os levantamentos deste projeto como especificação. Entregue o protótipo funcionando, a matriz de cobertura preenchida e o roteiro de demonstração. Percorra as etapas de implementação e verificação no workspace nesta execução.

## 1. Leia o plano e a implementação atual

1. Localize a raiz do projeto e leia `Sistemas/Plano do protótipo dos seis segmentos.md` e `Sistemas/Analises/README.md`. Use as três análises de cada segmento e as capturas vinculadas para conferir rótulos, campos, menus e estados.
2. Leia `protótipo/README.md`, `protótipo/Identidade visual.md`, `protótipo/index.html`, `protótipo/identidade.css`, `protótipo/styles.css` e os módulos em `protótipo/js/`. Inspecione a entrada de um produto existente e as convenções de rotas, sessão, perfis, catálogo e componentes antes de editar.
3. Confira a estrutura atual do workspace e preserve as alterações em andamento. Acrescente os seis produtos ao catálogo seguindo as convenções que encontrou. Reutilize os componentes e mecanismos existentes quando atenderem aos requisitos. Preserve links diretos e rotinas dos oito produtos já disponíveis.

| Segmento | Três referências | Telas e estados internos | Ocorrências de campos e controles |
|---|---|---:|---:|
| Logística | WMS Pro, DotCompany Transportadora e Drivvo Frota | 242 | 989 |
| Advocacia | ADVOCACIA (Fragasoft), Painel Adv e Judite | 120 | 494 |
| Contabilidade | FullContab, DotCompany Contador e Orizon Gestão | 135 | 557 |
| Recarga de veículos elétricos | AGL Recarga, LinkChargeHub e Apostol CSMS | 47 | 194 |
| Busca de editais | PNCP, Compras.gov.br e Portal de Compras Públicas | 25 | 336 |
| Videoconferência corporativa | MiroTalk SFU, plugNmeet e kMeet | 22 | 55 |
| **Total** | **18 análises** | **591** | **2.625** |

## 2. Crie a matriz de cobertura antes de desenvolver as telas

Extraia dos 18 arquivos `analise.md` as telas públicas e internas, os formulários, as abas, os diálogos, os estados, os campos editáveis e de leitura, as colunas, os filtros, os botões, as ações e os retornos descritos. Leia também os trechos de navegação e fluxos, onde aparecem ações fora das tabelas. Use extração programática para o conteúdo estruturado e revisão das análises e capturas para completar o que exige interpretação.

Registre, por ocorrência, o segmento, o sistema de origem, o identificador `P-` ou `S-` quando houver, a captura ou o trecho de referência, o tipo de elemento e o rótulo original. Mapeie a rota, a seção, o estado, o perfil e a condição de exibição no Tonni. Para campos, registre quando a fonte indicar tipo, formato, obrigatoriedade, opções, valor inicial e validação. Para ações, registre o resultado na tela e nos dados. Associe cada ocorrência a um cenário de verificação e atualize seu estado à medida que implementar e testar.

Os totais acima são do levantamento e incluem ocorrências repetidas entre sistemas. Quando várias referências trouxerem a mesma rotina, converja para uma tela ou componente Tonni e mantenha todos os vínculos de origem. Preserve diferenças de regra, perfil, visibilidade, opções ou resultado. Se a mesma rota tiver abas, diálogos ou estados observados, associe cada ocorrência ao ponto específico da interface em que ela pode ser conferida. Inclua os formulários públicos que constam no levantamento, além das 591 telas e estados internos.

Registre lacunas onde a documentação indicar acesso restrito ou evidência insuficiente, como o perfil de operador do Apostol e as abas de detalhe do PNCP. Quando houver uma representação demonstrativa, descreva o comportamento escolhido e registre a lacuna de origem. Use a matriz para distinguir o que já está implementado, o que já foi verificado e o que ainda depende de evidência.

## 3. Implemente a navegação e a interface Tonni

- **Catálogo e entradas.** Adicione seis cartões ao catálogo e um `index.html` por produto. Direcione cada entrada ao login demonstrativo, à escolha de perfil ou à consulta pública conforme o domínio. Mostre o produto, a empresa ou organização e a unidade quando fizerem parte do contexto. Mantenha sessões e dados isolados entre produtos.
- **Navegação.** Use rotas com hash, links diretos, histórico do navegador, seleção de contexto e menus agrupados pela operação do produto. Integre o **Mapa de telas**, o **Fluxo guiado** e a busca `Ctrl+K`. Faça os links abrirem também detalhes, abas e filtros. Ao retornar de um detalhe, restaure a busca, os filtros, a ordenação, a página e a posição da lista.
- **Identidade visual.** Reaproveite a marca, os estilos e a paleta Tonni. Use `#0e2448`, `#174b87` e `#ff914d` seguindo os tokens existentes. Defina hierarquia tipográfica, títulos de página claros, superfície principal clara, bordas leves, ícones consistentes e espaçamento previsível. Dê identidade a cada segmento na entrada e mantenha os componentes consistentes no restante do produto. Use os sistemas pesquisados como referência funcional e componha o layout com a identidade própria do Tonni.
- **Componentes e estados.** Use padrões reutilizáveis para painel, lista, filtros, formulários, diálogos, painel lateral, abas, anexos, calendário e relatórios. Permita abrir a lista filtrada a partir de um indicador. Cubra carregamento, lista vazia, busca sem resultados, permissão restrita, falha recuperável, confirmação e sucesso quando se aplicarem. Mantenha o preenchimento do formulário após erros de validação.
- **Responsividade e acessibilidade.** Garanta navegação em desktop, tablet e celular. Recolha o menu em telas estreitas, mantenha ações primárias acessíveis e adapte tabelas densas aos dispositivos. Use rótulos persistentes, HTML semântico, foco visível, operação por teclado, foco restaurado ao fechar diálogos, mensagens de erro junto ao campo e indicadores que também tenham texto. Respeite a preferência por movimento reduzido.

## 4. Implemente os seis produtos e seus cenários de aceite

Use a matriz como escopo integral. Os cenários abaixo demonstram as conexões principais entre telas. Em cada produto, implemente também os cadastros, relatórios, permissões, filtros, estados condicionais e demais ações que constarem de suas fontes.

### Logística

Inclua armazém, transporte, frota, cadastros, financeiro e fiscal, relatórios e administração. Cubra recebimento manual e por documento, devoluções, docas, lote, localização, palete, transferência, inventário, separação, expedição, cotação de frete, romaneio, rotas, entregas, ocorrências, comprovantes, manutenção, abastecimento, despesas e faturamento, conforme o inventário. Permita receber com a opção **Definir localização depois** e vincular a localização em uma etapa posterior.

**Cenário.** Receba e aloque um lote, separe um pedido, gere o romaneio e simule a entrega. Confira saldo, movimentação, histórico do cliente e relatório. Registre uma ocorrência de rota e confirme que ela aparece no acompanhamento e que a consulta filtrada da frota retorna os dados esperados.

### Advocacia

Inclua clientes, atendimento, processos, publicações, agenda, prazos, documentos, projetos, colaboração, financeiro e equipe. Preserve os campos e variações de CNJ, classe ou tipo, área, fase, vara, comarca, tribunal, partes, responsável, honorários e relato sigiloso, conforme as fontes. Cubra minutas, importação de carteira, solicitações, tarefas, aprovações, cobranças e portal do cliente conforme os estados levantados.

**Cenário.** Cadastre cliente e processo, vincule uma publicação fictícia, atribua prazo, anexe uma minuta e registre honorários. Confira agenda, histórico e informações exibidas para cada perfil. Valide o acesso ao relato sigiloso pelo menu e por link direto.

### Contabilidade

Inclua carteira, empresa, competência, plano de contas, centro de custo, escrituração, relatórios, fiscal, financeiro, folha, patrimônio, obrigações e documentos. Cubra notas, XML, documentos de exemplo, contas a pagar e receber, bancos, conciliação, calendário e rotinas de SPED documentadas. Centralize a regra que atualiza os relatórios após mudanças no lançamento.

**Cenário.** Registre um lançamento com empresa, período, histórico, contas e valor. Verifique o equilíbrio entre débito e crédito, a correção de uma tentativa desequilibrada e a atualização de razão, balancete e DRE no período correto. Troque de empresa e confirme o isolamento dos lançamentos.

### Recarga de veículos elétricos

Inclua estações, carregadores e conectores, monitoramento, sessões, motoristas, tarifas, carteira, pagamentos, faturas, cupons, benefícios, relatórios e administração. Modele disponibilidade, eventos e histórico. Permita consultar estação, plug, potência e tarifa conforme as variações observadas.

**Cenário.** Entre como motorista, selecione estação e conector, confira a tarifa e inicie e encerre a recarga simulada. Mostre duração, energia consumida, valor e atualização de disponibilidade no histórico do motorista e no painel do operador. Demonstre a resposta ao selecionar um conector indisponível.

### Busca de editais

Inclua editais e avisos, atas, contratos, sessões públicas e alertas onde documentados. Cubra palavra-chave, objeto, número, ano, órgão, unidade, UASG, esfera, UF, município, modalidade, situação, período, julgamento, fonte e os demais refinamentos encontrados. Modele os detalhes de identificação, itens, documentos, órgão, datas e andamento conforme a origem.

**Cenário.** Execute uma pesquisa sobre amostras municipal, estadual e federal. Abra um processo, consulte um anexo fictício, volte com os filtros preservados e exporte o recorte exibido. Teste uma pesquisa vazia e a recuperação de um detalhe temporariamente indisponível.

### Videoconferência corporativa

Inclua criação de sala, entrada por link ou código, proteção, prévia, dispositivos, permissões, participantes, chat, reações, mão levantada, layouts, quadro branco, compartilhamento, gravação, salas simultâneas e moderação. Modele os papéis documentados e os respectivos controles. Reproduza os estados da pré-entrada até o encerramento com participantes e mídia simulados.

**Cenário.** Crie uma reunião protegida, entre como ouvinte, alterne papéis simulados e admita um participante. Faça uma interação no chat, configure e abra salas simultâneas e encerre a reunião. Confira os controles por papel e o retorno quando um dispositivo ou uma permissão estiver indisponível.

## 5. Modele o comportamento e os dados

1. Organize a interface em torno da base estática do repositório. Declare menus, rotas, metadados de telas, campos, listas e permissões em módulos legíveis. Mantenha regras de domínio e operações que alteram vários registros fora da renderização. Reaproveite componentes sem forçar formulários de domínios distintos a seguir a mesma regra.
2. Crie dados fictícios versionados por produto e, onde pertinente, por empresa, unidade e perfil. Inclua exemplos suficientes para testar ordenação, paginação, filtros, estados e casos de permissão. Use `sessionStorage` para sessão demonstrativa e `IndexedDB` para os novos registros e anexos persistentes. Valide o contexto ao abrir links diretos. Permita restaurar os dados de exemplo por produto e confira que os outros produtos continuam com seus dados.
3. Faça todo controle interativo inventariado produzir o efeito previsto. Ao salvar, editar, cancelar, excluir, vincular ou avançar fase, atualize as telas relacionadas a partir da mesma fonte de estado. Trate validações, alterações parciais e tentativas repetidas de acordo com o fluxo. Faça buscas, filtros, anexos para abrir ou baixar e exportações funcionarem com os dados locais, nos formatos registrados pelas fontes.
4. Simule serviços externos com resultados que possam ser reproduzidos durante a demonstração. Isso vale para transportadoras e rastreamento, documentos fiscais, tribunais, portais oficiais, carregadores, pagamentos e mídia de reunião. Exemplos locais devem demonstrar sucesso, falha e indisponibilidade quando a tela prevê esses estados. Identifique resultados simulados nas telas que possam ser confundidas com ações reais.

## 6. Execute em etapas e verifique no navegador

1. **Inventário.** Concilie as ocorrências das 18 fontes com a matriz e registre as lacunas documentadas. Compare as contagens de origem com os números de referência do plano e explique diferenças encontradas.
2. **Base de navegação.** Integre as seis entradas e os componentes comuns. Verifique links diretos, troca de contexto, busca, volta para listas com filtros preservados e navegação por teclado nos primeiros fluxos.
3. **Fluxos completos.** Execute os seis cenários de aceite, um por produto, do início até o resultado. Verifique pelo menos um caminho de falha recuperável em cada segmento e a persistência após recarregar a página. Use o resultado funcional para completar telas e estados relacionados.
4. **Cobertura.** Complete e percorra o restante da matriz. Verifique os nomes dos campos, os valores possíveis, as condições, as permissões e os efeitos das ações. Uma ocorrência fica verificada quando o caminho descrito na matriz foi executado e o resultado observado corresponde ao esperado. Marque separadamente a representação simulada de pontos com lacuna de evidência.
5. **Revisão.** Abra o catálogo e os seis produtos no navegador. Teste celular, tablet e desktop, foco e teclado, ausência de erros de execução, funcionamento de anexos e exportações, consistência de totais, isolamento e reinício dos dados. Faça uma passagem pelas entradas e rotas dos oito produtos anteriores para detectar regressões. Use os comandos de verificação do projeto, quando existirem, e documente os cenários que executou.

## 7. Entregue e relate o resultado

Deixe o protótipo em `protótipo/`. Atualize `protótipo/README.md` com as seis entradas, o modo de execução local que você testou, os perfis de demonstração, os roteiros dos seis fluxos e o procedimento para restaurar dados. Salve a matriz no projeto e vincule-a no README. Use um formato pesquisável que permita consultar o estado de cobertura por segmento, sistema, tela e campo.

Na resposta final, aponte os arquivos de entrada, o README e a matriz. Resuma os fluxos executados, mostre por segmento quantas ocorrências foram implementadas e verificadas e identifique o que depende de evidência ou de ambiente. Se uma condição técnica impedir a verificação de um grupo, continue com as verificações independentes e descreva a condição e o item afetado. Declare a entrega completa somente quando cada item com evidência suficiente estiver implementado, acessível pela navegação do produto e conferido segundo a matriz.
