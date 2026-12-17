# Homologação conjunta local do Tonni Core

**14 de dezembro de 2026 · Aprovada nos cenários executados.** A ativação conjunta e a reversão funcionaram na base fictícia. A configuração padrão continua com oito módulos. A publicação em produção depende do aceite funcional e das integrações no ambiente de destino.

## O que foi testado

A solução compilou sem avisos ou erros. A suíte completa executou 471 testes .NET, todos aprovados. A varredura HTTP conferiu as rotas e a presença dos controles nos formulários de criação. Em cada módulo, a coluna **Ciclo completo** identifica o cadastro usado para criar, consultar, editar e excluir um registro autenticado.

| Módulo | Rotinas | Formulários | Controles | Ciclo completo | Outros cenários da regressão |
|---|---:|---:|---:|---|---|
| [Logística](../../docs/rastreabilidade/expansao-inventario.md#logistica) | 20 | 16 | 91 | Depositantes | Recebimento, reservas, transferência entre filiais, ondas e entrega |
| [Advocacia](../../docs/rastreabilidade/expansao-inventario.md#advocacia) | 11 | 10 | 55 | Clientes | Publicação revisada e prazo vinculado ao processo |
| [Contabilidade](../../docs/rastreabilidade/expansao-inventario.md#contabilidade) | 17 | 13 | 69 | Empresas | Partidas equilibradas, hierarquia das contas, balancete e estorno |
| [Recarga](../../docs/rastreabilidade/expansao-inventario.md#recarga) | 13 | 9 | 38 | Estações | Eventos OCPP simulados, medição e cálculo sem duplicidade |
| [Editais](../../docs/rastreabilidade/expansao-inventario.md#editais) | 5 | 1 | 4 | Alertas | Escopo de filial, combinação das fontes, documentos, atas e contratos |
| [Videoconferência](../../docs/rastreabilidade/expansao-inventario.md#videoconferencia) | 3 | 1 | 6 | Reuniões | Admissão, papéis, mídia, chat persistente e encerramento |
| [Óticas](../../docs/rastreabilidade/expansao-inventario.md#oticas) | 111 | 84 | 1.176 | Clientes | Permissão clínica, estoque, compras, caixa e baixa parcial |
| **Total** | **180** | **134** | **1.439** | **7 ciclos** | |

## Ensaios no Chrome

**Ondas de separação.** A seleção persistiu ao pesquisar e editar. A liberação consolidou a reserva por lote e endereço. Uma divergência bloqueou a conclusão até a recontagem e permaneceu no histórico. A 390 px, o cancelamento devolveu o pedido à fila e conservou as reservas dos outros pedidos. A paginação trouxe 25, 25 e 1 registros distintos. A tela impediu selecionar mais de 50 pedidos. A tentativa sem estoque suficiente terminou sem reserva parcial.

[Seleção de pedidos](videoconferencia/onda-selecao.png) · [Histórico da onda concluída](videoconferencia/onda-concluida.png)

**Videoconferência.** Duas sessões do Chrome usaram o LiveKit local com câmera e áudio sintéticos. O organizador admitiu um ouvinte. Ambos trocaram mensagens. O teste verificou busca sem acentos, tela estreita, pausa, retomada e remoção. Com a reunião encerrada, o convidado perdeu o acesso e a organização pôde consultar o histórico em modo de leitura. O LiveKit para Windows informou indisponibilidade do gerenciamento de capacidade por CPU. A capacidade de produção e a reconexão entre redes continuam sem avaliação.

[Histórico da reunião](videoconferencia/chat-encerrado.png) · [Resultados da execução, incluindo as rotas por módulo](videoconferencia/resultado.json)

## Ativação e reversão

| Configuração local | Entradas e serviços de processamento | Saúde e login dos oito originais | Saúde e login dos sete novos |
|---|---:|---|---|
| Homologação conjunta | 15 | HTTP 200 | HTTP 200 |
| Após a reversão | 8 | HTTP 200 | HTTP 404 |

Os dois processos de teste encerraram normalmente e liberaram as portas. O MySQL de teste foi encerrado sem clientes ativos.

## Limites do aceite

Das 1.286 referências de origem, 931 têm uma rota candidata e 355 ainda estão sem rota. A revisão detalhou o escopo de 41 referências. As associações indicam onde conferir uma função. A equivalência de cada campo, ação e regra de negócio ainda exige validação específica.

Entre as pendências estão a conferência cega em Logística, a importação pelo DJEN, as obrigações fiscais, o carregador físico, os alertas agendados de Editais, as salas simultâneas e as integrações fiscais e bancárias de Óticas.

[Matriz das referências](../../docs/rastreabilidade/expansao-inventario.md) · [Roteiro de ensaios e critérios de publicação](../../docs/rastreabilidade/expansao.md)
