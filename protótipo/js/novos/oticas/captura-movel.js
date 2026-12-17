"use strict";

(() => {
  const O = window.TonniOticas, U = window.TonniUI;
  const {escape:e,form,route,link,panel,title} = U;
  const accept = ["image/jpeg","image/png","image/webp"];
  const limit = 5*1024*1024;
  const pair = value => String(value || "").trim().toUpperCase().replace(/^OT:/,"");
  const codeFor = record=>record.codigo || record.id.slice(0,8).toUpperCase();
  const check = O.domain.hold;

  function qrCapture(raw) {
    const qr = window.qrcode(0,"M");
    qr.addData(raw);
    qr.make();
    return '<img class="ot-capture-code" width="164" height="164" alt="Código QR de captura" src="'+e(qr.createDataURL(5,10))+'">';
  }

  function mobileCapture(current) {
    return title("Captura móvel","Prepare uma foto para vincular ao Tonni Óticas")+
      panel('<p>Informe o código mostrado no cadastro da captura e exporte a foto. Depois, importe o arquivo no mesmo cadastro.</p>'+
        '<form class="tn-form" data-form="ot-foto-movel"><div class="tn-form-grid">'+
        '<label class="tn-field"><span>Código da captura</span><input name="codigo" maxlength="11" pattern="(OT:)?[A-Fa-f0-9]{8}" required value="'+
        e(pair(current.query.get("codigo")))+'"></label><label class="tn-field"><span>Imagem JPEG, PNG ou WebP</span>'+
        '<input name="arquivo" type="file" accept="'+accept.join(",")+'" capture="environment" required></label></div>'+
        '<p class="tn-form-error" role="alert" hidden></p><footer class="tn-form-footer"><button class="button primary">Exportar foto</button></footer></form>'+
        link(route("entrar"),"Área de trabalho","text-link"));
  }

  async function submitMobile(action,element,current,ctx,services) {
    if(action!=="ot-foto-movel" && action!=="ot-importar-foto") return false;
    const file=element.elements.arquivo?.files[0];
    check(file,"Selecione um arquivo.");
    if(action==="ot-foto-movel") {
      const code=pair(element.elements.codigo.value);
      check(/^[A-F0-9]{8}$/.test(code) && accept.includes(file.type) && file.size<=limit,"Use um código válido e uma imagem de até 5 MB.");
      const reader = new FileReader();
      const binary = await new Promise((resolve,reject)=>{
        reader.onload=()=>resolve(String(reader.result).split(",",2)[1]);
        reader.onerror=()=>reject(new Error("A imagem não pôde ser lida."));
        reader.readAsDataURL(file);
      });
      U.download("captura-"+code+".json",JSON.stringify({codigo:code,tipo:file.type,nome:file.name,imagem:binary}),"application/json;charset=utf-8");
      element.querySelector(".tn-form-error").hidden = true;
    } else {
      const [path,,id]=current.parts;
      check(path==="capturas" && O.pages.capturas.writers.includes(ctx.role) &&
        O.permissions(current.data,current.session,path,"gerenciar"),"A captura não pode ser alterada neste perfil.");
      check(file.size<=Math.ceil(limit*4/3)+4096,"O arquivo de captura excede o limite.");
      const payload=JSON.parse(await file.text());
      check(accept.includes(payload?.tipo) && typeof payload?.imagem==="string" && /^[A-Za-z0-9+/]+={0,2}$/.test(payload.imagem),
        "Este arquivo não é uma captura do Tonni.");
      const bytes=Uint8Array.from(atob(payload.imagem),letter=>letter.charCodeAt(0));
      check(bytes.length<=limit,"A foto deve ter até 5 MB.");
      await services.mutate(store=>{
        const record=O.domain.from(store,"capturas",id,ctx.unit);
        check(record.status==="Rascunho" && pair(payload.codigo)===codeFor(record),"O código pertence a outra captura ou ela já foi vinculada.");
        record.arquivo={name:String(payload.nome || "foto").slice(0,128),blob:new Blob([bytes],{type:payload.tipo})};
        O.act(store,"capturas",id,"vincular-captura",{},ctx);
      });
      services.notify("Imagem importada e vinculada ao cadastro.");
    }
    return true;
  }

  function importMobile(record,node,services) {
    const code=codeFor(record);
    const href=route("foto-movel",new URLSearchParams({codigo:code}));
    return services.showDialog("Parear foto pelo código",
      '<div class="tn-dialog-content"><p>Código '+e(code)+'</p>'+qrCapture("OT:"+code)+
      '<p>'+link(href,"Abrir captura móvel","button secondary",'target="_blank" rel="noopener"')+'</p>'+
      form("ot-importar-foto",[{id:"arquivo",label:"Arquivo de captura exportado",type:"file",required:true}],{},{},"Importar e vincular imagem")+'</div>',node);
  }

  Object.assign(O,{mobileCapture,qrCapture,submitMobile,importMobile});
})();
