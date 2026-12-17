"use strict";

(() => {
  const O = window.TonniOticas;
  const D = window.TonniDados;
  const U = window.TonniUI;
  const {normalize} = U;

  function csvRows(contents) {
    const input = contents.replace(/^\uFEFF/,"");
    const header = input.split(/\r?\n/,1)[0];
    const separator = header.includes(";") ? ";" : ",";
    const rows = [];
    let current = [];
    let field = "";
    let quoted = false;
    for (let i=0;i<input.length;i++) {
      const char = input[i];
      if (char==='"') {
        if (quoted && input[i+1]==='"') {
          field += char;
          i++;
        } else quoted = !quoted;
      } else if (!quoted && (char===separator || char==="\n")) {
        current.push(field.trim());
        field = "";
        if (char==="\n") {
          if (current.some(Boolean)) rows.push(current);
          current = [];
        }
      } else field += char;
    }
    if (quoted) throw new Error("A planilha tem um campo sem aspas de fechamento.");
    current.push(field.trim());
    if (current.some(Boolean)) rows.push(current);
    if (rows.length<2) throw new Error("Inclua cabeçalho e pelo menos uma linha de dados.");
    const [labels,...data] = rows;
    const keys = labels.map(value=>normalize(value).replace(/\s+/g,""));
    if (data.some(row=>row.length!==keys.length)) throw new Error("As linhas devem ter a mesma quantidade de colunas do cabeçalho.");
    return data.map(row=>Object.fromEntries(keys.map((key,index)=>[key,row[index]])));
  }

  function nfRows(contents) {
    const xml = new DOMParser().parseFromString(contents,"application/xml");
    if (xml.querySelector("parsererror") || !xml.querySelector("ide > nNF")) throw new Error("O arquivo precisa ser um XML de nota válido.");
    const get = (node,tag) => node.querySelector(tag)?.textContent.trim() || "";
    const rows = [...xml.querySelectorAll("det > prod")].map(node=>({
      sku:get(node,"cProd"),barra:get(node,"cEAN"),nome:get(node,"xProd"),
      quantidade:Number(get(node,"qCom")),custo:Number(get(node,"vUnCom")),
    }));
    if (!rows.length || rows.some(row=>!(row.quantidade>0 && row.custo>=0))) throw new Error("A nota precisa ter itens com quantidade e preço válidos.");
    return {documento:get(xml,"ide > nNF"),rows};
  }

  function bankRows(contents) {
    const rows = [...contents.matchAll(/<STMTTRN>([\s\S]+?)(?:<\/STMTTRN>|(?=<STMTTRN>|<\/BANKTRANLIST>))/gi)].map(([,row])=>{
      const get = tag => new RegExp("<"+tag+">([^<\\r\\n]+)","i").exec(row)?.[1].trim();
      const rawDate = get("DTPOSTED");
      return {referencia:get("FITID"),valor:Number(get("TRNAMT")),nome:get("MEMO") || get("NAME") || "Lançamento de extrato",
        data:rawDate?.slice(0,8).replace(/^(....)(..)(..)$/,"$1-$2-$3")};
    });
    if (!rows.length || rows.some(row=>!row.referencia || !row.data || !Number.isFinite(row.valor)))
      throw new Error("O arquivo OFX precisa conter data, valor e identificador em cada lançamento.");
    return rows;
  }

  function parse(type,contents) {
    if (type==="Compras") return nfRows(contents);
    if (type==="Conciliação") return {rows:bankRows(contents)};
    if (type==="Backup JSON") {
      const json = JSON.parse(contents);
      if (json.produto!=="oticas" || !json.dados || typeof json.dados!=="object" || Array.isArray(json.dados))
        throw new Error("Selecione um backup exportado pelo Tonni Óticas.");
      return {rows:Object.entries(json.dados).filter(([key,rows])=>O.pages[key] && Array.isArray(rows))
        .map(([nome,rows])=>({nome,quantidade:rows.length})),backup:json};
    }
    const rows = csvRows(contents).map(item=>({...item,valor:item.valor==="" || item.valor==null?undefined:Number(item.valor.replace(",","."))}));
    if (rows.some(row=>!row.nome || row.valor!==undefined && !Number.isFinite(row.valor)))
      throw new Error("Use a coluna nome e preencha valores numéricos quando informados.");
    return {rows};
  }

  function billRows(rows) {
    const valueOf = raw => {
      const number = String(raw ?? "").trim().replace(/^R\$\s*/,"");
      return Number(number.includes(",")?number.replaceAll(".","").replace(",","."):number);
    };
    const dateOf = raw => {
      if (/^\d{5}$/.test(raw || "")) return new Date(Date.UTC(1899,11,30)+Number(raw)*86400000).toISOString().slice(0,10);
      if (/^\d{2}\/\d{2}\/\d{4}$/.test(raw || "")) return raw.split("/").reverse().join("-");
      return raw;
    };
    const output = rows.map(row=>({...row,nome:row.nome || row.descricao,valor:valueOf(row.valor),vencimento:dateOf(row.vencimento || row.prazo),
      parcelas:row.parcelas?Number(row.parcelas):1}));
    if (!output.length || output.some(row=>!row.nome || !row.fornecedor || !Number.isFinite(row.valor) || row.valor<=0 ||
      !/^\d{4}-\d{2}-\d{2}$/.test(row.vencimento || "") || !Number.isInteger(row.parcelas) || row.parcelas<1))
      throw new Error("Informe nome, fornecedor, valor positivo e vencimento em todas as linhas.");
    return {rows:output};
  }

  const xmlDocument = content => {
    const result = new DOMParser().parseFromString(content,"application/xml");
    if(result.querySelector("parsererror")) throw new Error("O XML da planilha não é válido.");
    return result;
  };

  async function sheetParts(file,select) {
    const buffer=await file.arrayBuffer(), view=new DataView(buffer), decoder=new TextDecoder();
    const u16=offset=>view.getUint16(offset,true),u32=offset=>view.getUint32(offset,true);
    let end=buffer.byteLength-22;
    for(;end>=Math.max(0,buffer.byteLength-65557) && u32(end)!==0x06054b50;end--){}
    if(end<Math.max(0,buffer.byteLength-65557)) throw new Error("A planilha não tem um pacote ZIP válido.");
    let cursor=u32(end+16);
    const parts={};
    for(let index=0;index<u16(end+10);index++) {
      if(u32(cursor)!==0x02014b50) throw new Error("Diretório de arquivos da planilha inválido.");
      const length=u16(cursor+28),name=decoder.decode(new Uint8Array(buffer,cursor+46,length));
      const next=cursor+46+length+u16(cursor+30)+u16(cursor+32);
      if(select(name)) {
        const method=u16(cursor+10),size=u32(cursor+24),local=u32(cursor+42);
        if(size>4*1024*1024 || u32(local)!==0x04034b50) throw new Error("As partes da planilha devem ter até 4 MB.");
        const start=local+30+u16(local+26)+u16(local+28);
        const packed=file.slice(start,start+u32(cursor+20));
        if(method===0) parts[name]=await packed.text();
        else if(method===8) {
          const reader=packed.stream().pipeThrough(new DecompressionStream("deflate-raw")).getReader();
          const chunks=[];
          let total=0;
          for(;;) {
            const {done,value}=await reader.read();
            if(done) break;
            total+=value.length;
            if(total>size) {await reader.cancel();throw new Error("Tamanho descompactado da planilha inválido.");}
            chunks.push(value);
          }
          parts[name]=await new Blob(chunks).text();
        } else throw new Error("A compactação da planilha não é suportada.");
      }
      cursor=next;
    }
    return parts;
  }

  async function parseBills(file) {
    if(/\.xml$/i.test(file.name)) {
      const doc=xmlDocument(await file.text());
      return billRows([...doc.querySelectorAll("titulo")].map(row=>Object.fromEntries([...row.children]
        .map(cell=>[normalize(cell.localName),cell.textContent.trim()]))));
    }
    if(!/\.(xlsx|ods)$/i.test(file.name)) return billRows(csvRows(await file.text()));
    const ods=/\.ods$/i.test(file.name);
    const parts=await sheetParts(file,name=>ods?name==="content.xml":/^xl\/(sharedStrings\.xml|worksheets\/sheet1\.xml)$/.test(name));
    const sheet=parts[ods?"content.xml":"xl/worksheets/sheet1.xml"];
    if(!sheet) throw new Error("Use a primeira aba no modelo de contas a pagar.");
    const doc=xmlDocument(sheet);
    const family = (root,tag)=>[...root.getElementsByTagNameNS("*",tag)];
    const strings=parts["xl/sharedStrings.xml"]?family(xmlDocument(parts["xl/sharedStrings.xml"]),"si").map(row=>row.textContent):[];
    const lineItems=family(doc,ods?"table-row":"row").slice(0,1001).map(row=>{
      const result=[];
      for(const cell of family(row,ods?"table-cell":"c")) {
        if(ods) {
          const repeats=Math.min(50,Number(cell.getAttribute("table:number-columns-repeated") || 1));
          result.push(...Array.from({length:repeats},()=>cell.getAttribute("office:date-value") || cell.textContent.trim()));
          continue;
        }
        const reference=cell.getAttribute("r")?.match(/^[A-Z]+/)?.[0];
        const index=reference?[...reference].reduce((sum,char)=>26*sum+char.charCodeAt(0)-64,0)-1:result.length;
        if(index>50) continue;
        const value=family(cell,"v")[0]?.textContent;
        const type=cell.getAttribute("t");
        result[index]=type==="s"?strings[Number(value)]:type==="inlineStr"?family(cell,"t").map(row=>row.textContent).join(""):value;
      }
      return result;
    }).filter(row=>row.some(value=>value?.trim()));
    const labels=(lineItems.shift() || []).map(value=>normalize(value).replace(/\s+/g,""));
    return billRows(lineItems.map(row=>Object.fromEntries(labels.flatMap((key,index)=>key?[[key,row[index]]]:[]))));
  }

  const examples = {
    "compras.xml":()=>["<?xml version=\"1.0\" encoding=\"UTF-8\"?>","<NFe><infNFe><ide><nNF>10420</nNF></ide>",
      "<det><prod><cProd>ARM-054</cProd><cEAN>10420001</cEAN><xProd>Armação Aurora 54</xProd><qCom>2</qCom><vUnCom>62</vUnCom></prod></det>",
      "</infNFe></NFe>"].join("\n"),
    "extrato.ofx":()=>"<OFX><BANKTRANLIST><STMTTRN><DTPOSTED>"+D.hoje().replaceAll("-","")+
      "<TRNAMT>60.00<FITID>OFX-DEMO-01<MEMO>Recebimento de teste</STMTTRN></BANKTRANLIST></OFX>",
    "clientes.csv":()=>"\uFEFFnome;email;telefone;cidade\nCliente Exemplo;cliente@example.invalid;(11) 0000-0001;São Paulo\n",
    "produtos.csv":()=>"\uFEFFnome;sku;tipo;valor\nArmação Exemplo;SKU-DEMO-01;Armação;120.00\n",
    "precos.csv":()=>"\uFEFFnome;sku;valor\nArmação Aurora 54;ARM-054;125.00\n",
    "contas-a-pagar.csv":()=>"\uFEFFnome;fornecedor;valor;vencimento;documento;parcelas\nReposição demonstrativa;Distribuidora Prisma;150.00;"+D.hoje()+";DEMO-150;3\n",
  };
  function downloadExample(name) {
    if (examples[name]) U.download(name,examples[name]());
  }

  async function examine(path,form,store) {
    const file = form.elements.arquivo?.files[0];
    if (!file) throw new Error("Selecione um arquivo fictício para visualizar.");
    if (file.size>10*1024*1024) throw new Error("Escolha um arquivo de até 10 MB.");
    const type = path==="compras"?"Compras":path==="conciliacao"?"Conciliação":form.elements.tipo.value;
    const parsed = type==="Contas a pagar"?await parseBills(file):parse(type,await file.text());
    if (path==="compras" && parsed.rows.length===1) {
      const [line] = parsed.rows;
      const product = (store.produtos || []).find(item=>item.sku===line.sku || item.barra===line.barra);
      form.elements.documento.value = parsed.documento;
      form.elements.quantidade.value = line.quantidade;
      form.elements.custo.value = line.custo;
      if (product) form.elements.produto.value = product.id;
    }
    if (path==="conciliacao" && parsed.rows.length===1) {
      const [line] = parsed.rows;
      form.elements.nome.value = line.nome;
      form.elements.valor.value = Math.abs(line.valor);
      form.elements.data.value = line.data;
    }
    return parsed;
  }

  async function readImport(values) {
    if (values.arquivo?.blob) {
      if (values.arquivo.blob.size>10*1024*1024) throw new Error("Escolha um arquivo de até 10 MB.");
      return values.tipo==="Contas a pagar"?await parseBills(values.arquivo.blob):parse(values.tipo,await values.arquivo.blob.text());
    }
    return undefined;
  }

  function applyImport(store,record,ctx) {
    const parsed = record.previa;
    if (!parsed) throw new Error("Adicione um arquivo válido ao lote antes de confirmar.");
    if (parsed.backup) {
      if (parsed.backup.empresa!==ctx.org) throw new Error("Abra a empresa do backup para importar seus dados.");
      for (const [collection,rows] of Object.entries(parsed.backup.dados)) {
        if (!O.pages[collection] && collection!=="historico") continue;
        if (!Array.isArray(rows) || rows.some(item=>!item?.id || typeof item.nome!=="string"))
          throw new Error("O backup tem uma tabela inválida.");
        const existing = store[collection] ||= [];
        for (const row of rows) if (!existing.some(item=>item.id===row.id)) existing.push(row);
      }
      return;
    }
    for (const row of parsed.rows) {
      if (record.tipo==="Clientes") {
        if (!(store.clientes || []).some(item=>item.email && item.email===row.email || item.nome===row.nome))
          O.create(store,"clientes",{nome:row.nome,tipo:"Física",email:row.email,telefone:row.telefone,cidade:row.cidade},ctx);
      } else if (record.tipo==="Produtos" || record.tipo==="Planilha de preços") {
        if (!row.sku) throw new Error("Preencha o SKU em todas as linhas.");
        const product = (store.produtos || []).find(item=>item.sku===row.sku);
        if (record.tipo==="Planilha de preços") {
          if (!product || row.valor==null || row.valor<0) throw new Error("SKU desconhecido ou preço inválido para "+row.nome+".");
          product.valor = row.valor;
          for (const position of store.estoque || []) if (position.produto===product.id && position.loja===ctx.unit) position.valor = row.valor;
        } else if (!product) O.create(store,"produtos",{nome:row.nome,sku:row.sku,tipo:row.tipo || "Armação",valor:row.valor},ctx);
      } else if (record.tipo==="Contas a pagar") {
        const supplier = (store.fornecedores || []).find(item=>normalize(item.nome)===normalize(row.fornecedor) ||
          item.id===row.fornecedor || item.documento===row.fornecedor);
        if(!supplier) throw new Error("Cadastre o fornecedor "+row.fornecedor+" antes de confirmar.");
        if (row.documento && (store.pagar || []).some(item=>item.fornecedor===supplier.id && item.referencia===row.documento && item.status!=="Cancelado"))
          throw new Error("O título "+row.documento+" já foi importado para este fornecedor.");
        O.create(store,"pagar",{nome:row.nome,fornecedor:supplier.id,valor:row.valor,prazo:row.vencimento,referencia:row.documento,
          tipo:row.parcelas>1?"Parcelada":"Única",parcelas:row.parcelas,importacao:record.id},ctx);
      } else {
        D.append(store,"historico",D.newRecord({nome:row.nome,colecao:"importacao",registro:record.id,obs:"Histórico importado",autor:ctx.role},"Importado"));
      }
    }
  }

  Object.assign(O,{examine,readImport,applyImport,downloadExample});
})();
