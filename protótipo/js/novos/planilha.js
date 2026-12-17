"use strict";

(() => {
  const e = window.TonniUI.escape;

  function xlsx(rows) {
    const xmlns = "http://schemas.openxmlformats.org";
    const sheet = '<worksheet xmlns="'+xmlns+'/spreadsheetml/2006/main"><sheetData>'+
      rows.map((row,i)=>'<row r="'+(i+1)+'">'+row.map(value=>'<c t="inlineStr"><is><t>'+e(value)+'</t></is></c>').join('')+'</row>').join('')+
      '</sheetData></worksheet>';
    const files = {
      "[Content_Types].xml":'<Types xmlns="'+xmlns+'/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>',
      "_rels/.rels":'<Relationships xmlns="'+xmlns+'/package/2006/relationships"><Relationship Id="rId1" Type="'+xmlns+'/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>',
      "xl/workbook.xml":'<workbook xmlns="'+xmlns+'/spreadsheetml/2006/main" xmlns:r="'+xmlns+'/officeDocument/2006/relationships"><sheets><sheet name="Contratações" sheetId="1" r:id="rId1"/></sheets></workbook>',
      "xl/_rels/workbook.xml.rels":'<Relationships xmlns="'+xmlns+'/package/2006/relationships"><Relationship Id="rId1" Type="'+xmlns+'/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>',
      "xl/worksheets/sheet1.xml":sheet,
    };
    return zipStore(files);
  }

  function zipStore(files) {
    const encoder = new TextEncoder();
    const local = [], central = [];
    let offset = 0, directorySize = 0;
    const header = (length, shorts, ints) => {
      const bytes = new Uint8Array(length), view = new DataView(bytes.buffer);
      for (const [at,v] of Object.entries(shorts)) view.setUint16(Number(at),v,true);
      for (const [at,v] of Object.entries(ints)) view.setUint32(Number(at),v,true);
      return bytes;
    };
    for (const [path,contents] of Object.entries(files)) {
      const name = encoder.encode(path), payload = encoder.encode(contents);
      let crc = 0xffffffff;
      for (const byte of payload) {
        crc ^= byte;
        for (let i=0;i<8;i++) crc = (crc>>>1)^((crc&1)?0xedb88320:0);
      }
      crc ^= 0xffffffff;
      const body = header(30,{4:20,26:name.length},{0:0x04034b50,14:crc,18:payload.length,22:payload.length});
      const entry = header(46,{4:20,6:20,28:name.length},{0:0x02014b50,16:crc,20:payload.length,24:payload.length,42:offset});
      local.push(body,name,payload);
      central.push(entry,name);
      offset += body.length+name.length+payload.length;
      directorySize += entry.length+name.length;
    }
    const count = Object.keys(files).length;
    const end = header(22,{8:count,10:count},{0:0x06054b50,12:directorySize,16:offset});
    return new Blob([...local,...central,end]);
  }

  window.TonniUI.xlsx = xlsx;
})();
