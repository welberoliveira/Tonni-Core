"use strict";

(() => {
  const identities = {
    extintores: {
      blue:"#194979", dark:"#102f56", pale:"#e9f1fc", orange:"#fa8149",
      label:"Extintores", headline:"Inspeção, recarga e entrega",
      companies:[
        ["Escudo Engenharia de Incêndio","Belo Horizonte","Contagem","Nova Lima","Edifício Alameda","Bloco A · térreo","EXT-0421","Bruno Teixeira",48,28240,6],
        ["Vértice Proteção Contra Incêndio","Montes Claros","Bocaiuva","Janaúba","Centro Comercial Acácia","Torre B · recepção","EXT-0738","Renata Moura",26,17980,4]
      ]
    },
    sst: {
      blue:"#176489", dark:"#10354f", pale:"#e6f4fa", orange:"#fa9257",
      label:"Medicina e SST", headline:"Prevenção, saúde e obrigações",
      companies:[
        ["Vitalis Saúde Ocupacional","Belo Horizonte","Betim","Contagem","Clínica Horizonte","Unidade assistencial · Bloco B","SST-219","Helena Prado",64,37812,9],
        ["Nexo Ocupacional","Juiz de Fora","Matias Barbosa","Barbacena","Indústria Três Rios","Unidade metalúrgica · setor 04","SST-408","Leila Andrade",38,24190,7]
      ]
    },
    climatizacao: {
      blue:"#216db0", dark:"#153966", pale:"#e9f3ff", orange:"#ff9353",
      label:"Climatização", headline:"Equipamentos, PMOC e manutenção",
      companies:[
        ["Brisa Engenharia Térmica","Belo Horizonte","Nova Lima","Contagem","Clínica Horizonte","Unidade assistencial · Sala 02","OS-0812","Caio Ribeiro",72,64500,10],
        ["Termovale Serviços Técnicos","Governador Valadares","Ipatinga","Timóteo","Laboratório Boa Vista","Sala de equipamentos · piso 1","OS-0916","Clara Ramos",33,28840,5]
      ]
    },
    seguranca: {
      blue:"#254ea6", dark:"#172e67", pale:"#edf1ff", orange:"#ff884a",
      label:"Segurança eletrônica", headline:"Centrais, ocorrências e atendimento",
      companies:[
        ["Órbita Segurança Eletrônica","Belo Horizonte","Contagem","Sabará","Edifício Alameda","Portaria principal","OS-0644","Marina Souza",54,42680,7],
        ["VigiaSul Monitoramento","Pouso Alegre","Itajubá","Varginha","Centro Empresarial Ipê","Guarita · acesso sul","OS-0974","Eduardo Reis",29,21560,3]
      ]
    },
    dedetizacao: {
      blue:"#216b88", dark:"#123d57", pale:"#e9f5f9", orange:"#f88a40",
      label:"Dedetização", headline:"Visitas, manejo e certificados",
      companies:[
        ["Raiz Controle Ambiental","Belo Horizonte","Betim","Ibirité","Mercado Estação","Área de recebimento","OS-0517","João Matos",39,21780,6],
        ["Vereda Manejo Integrado","Uberlândia","Araguari","Patrocínio","Cooperativa Campo Vivo","Armazém · entrada leste","OS-0939","Lívia Fernandes",24,14850,4]
      ]
    },
    "agua-e-gas": {
      blue:"#1679ad", dark:"#133b5d", pale:"#e5f5fd", orange:"#ff8c48",
      label:"Água e Gás", headline:"Pedidos, entregas e vasilhames",
      companies:[
        ["Águas do Bosque Distribuição","Belo Horizonte","Contagem","Ribeirão das Neves","Mercado Estação","Loja do bairro Floresta","PED-0326","Lucas Rocha",118,32450,13],
        ["Ponto Serra Água e Gás","Sete Lagoas","Prudente de Morais","Matozinhos","Padaria Ventania","Av. dos Pomares · balcão","PED-0761","Bianca Alves",67,18230,8]
      ]
    },
    "energia-solar": {
      blue:"#205d9e", dark:"#183461", pale:"#e9f1fd", orange:"#ff9a49",
      label:"Energia Solar", headline:"Do dimensionamento à homologação",
      companies:[
        ["Horizonte Engenharia Solar","Belo Horizonte","Nova Lima","Brumadinho","Armazém Nova Serra","Unidade consumidora · Centro","SOL-0135","Bianca Lima",31,184200,4],
        ["Prisma Fotovoltaica","Uberaba","Araxá","Conceição das Alagoas","Ateliê Três Pontes","Cobertura da unidade oeste","SOL-0418","Pedro Matias",17,96500,3]
      ]
    },
    locacao: {
      blue:"#365f98", dark:"#1c365e", pale:"#eef3fc", orange:"#f88740",
      label:"Locação de equipamentos", headline:"Reservas, entregas e devoluções",
      companies:[
        ["Marco Locações","Belo Horizonte","Contagem","Ibirité","Construtora Campo Novo","Obra Mirante · portaria","LOC-0178","Rita Nunes",53,38600,5],
        ["Eixo Equipamentos","Divinópolis","Itaúna","Nova Serrana","Obras Vila das Artes","Canteiro Nave 3 · portão 2","LOC-0562","Felipe Tavares",34,24960,4]
      ]
    }
  };

  function dataset(id, original) {
    const identity = identities[id];
    const branchKeys = ["matriz", "regional", "unidade"];
    return identity.companies.map((record, i) => {
      const [name, city, regional, unit, client, place, code, person, volume, revenue, pending] = record;
      const branches = [city, regional, unit].map((branchCity, j) => ({
        id: branchKeys[j],
        name: (j ? "Filial " : "Matriz ") + branchCity,
        city: branchCity
      }));
      return {
        id: i ? "empresa-b" : "empresa-a", name, branches, admin: i ? "Natália Campos" : "Patrícia Melo", person,
        fixture: { ...original, client, place, code, person },
        volume, revenue, pending, serviceLevel: i ? 94 : 97
      };
    });
  }

  window.TonniIdentity = { identities, dataset };
})();

