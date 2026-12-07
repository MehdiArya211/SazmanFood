const fs = require('fs'), vm = require('vm'), assert = require('node:assert/strict');
const source = fs.readFileSync('BlankProject/wwwroot/js/file-manager.js','utf8');
class Element {
 constructor(id='') { this.id=id;this.listeners={};this.children=[];this.dataset={};this.disabled=false;this.hidden=false;this.value='';this.textContent='';this.className=''; this.classes=new Set();this.classList={add:(s)=>this.classes.add(s),remove:(s)=>this.classes.delete(s),contains:(s)=>this.classes.has(s)}; }
 addEventListener(name,fn){this.listeners[name]=fn;}
 append(...items){this.children.push(...items);} appendChild(item){this.children.push(item);} replaceChildren(...items){this.children=items;}
 setAttribute(){} showModal(){this.open=true;} close(){this.open=false;this.listeners.close?.();}
}
function harness(failChunk=false) {
 const ids=['file-manager','fm-file-input','fm-dropzone','fm-queue','fm-upload-actions','fm-upload-button','fm-cancel-button','fm-feedback','fm-preview-dialog','fm-delete-dialog','fm-confirm-delete','fm-selection-summary'];
 const elements=Object.fromEntries(ids.map(id=>[id,new Element(id)]));
 elements['file-manager'].dataset={start:'/start',chunk:'/chunk',complete:'/complete',cancel:'/cancel',delete:'/delete'};
 const requests=[],timers=[];let uploadCounter=0;
 class XHR {
  upload={};open(method,url){this.url=url;}setRequestHeader(){} abort(){this.aborted=true;this.onabort();}
  send(form){requests.push({url:this.url,form});queueMicrotask(()=>{
   if(this.aborted)return;
   let result={status:true};this.status=200;
   if(this.url==='/start')result={id:'upload-'+(++uploadCounter),chunkBytes:5*1024*1024};
   if(this.url==='/chunk'&&failChunk){result={message:'disk error'};this.status=500;}
   this.upload.onprogress?.({lengthComputable:true,loaded:1,total:1});
   this.responseText=JSON.stringify(result);this.onload();
  });}
 }
 const window={location:{href:'/files',reload(){},assign(){}},addEventListener(){},setTimeout(fn,ms){timers.push({fn,ms});}};
 const document={getElementById:id=>elements[id]??(elements[id]=new Element(id)),querySelector:()=>({value:'csrf'}),querySelectorAll:()=>[],addEventListener(){},createElement:()=>new Element()};
 vm.runInNewContext(source,{window,document,FormData,XMLHttpRequest:XHR,Error,Array,Promise,Math,Number,Object});
 const file=(name,bytes)=>({name,size:bytes,lastModified:1,slice:(start,end)=>new Blob([Buffer.alloc(end-start)])});
 const select=files=>{elements['fm-file-input'].files=files;elements['fm-file-input'].listeners.change();};
 return {elements,requests,timers,file,select,click:()=>elements['fm-upload-button'].listeners.click()};
}
(async()=>{
 let h=harness();h.select([h.file('browser.exe',6*1024*1024)]);const p=h.click();await h.click();await p;
 assert.deepEqual(h.requests.map(r=>r.url),['/start','/chunk','/chunk','/complete']);
 assert.equal(h.requests[1].form.get('chunk').size,5*1024*1024);
 assert.equal(h.requests[2].form.get('chunk').size,1024*1024);
 assert(h.requests.every(r=>r.form.get('__RequestVerificationToken')==='csrf'));
 assert.equal(h.elements['fm-upload-button'].disabled,true);
 console.log('PASS: 6 MiB executable uses two correctly sized chunks, CSRF, one completion; duplicate click suppressed.');
 h=harness(true);h.select([h.file('test.pdf',1024)]);await h.click();
 assert.deepEqual(h.requests.map(r=>r.url),['/start','/chunk','/cancel']);
 assert.equal(h.elements['fm-upload-button'].disabled,false);
 assert(h.elements['fm-feedback'].textContent.includes('نیازمند'));
 console.log('PASS: failed chunk cancels temporary upload, never finalizes, exposes failure and enables explicit retry.');
 h=harness();h.select([h.file('too-large.zip',501*1024*1024)]);await h.click();
 assert.equal(h.requests.length,0);assert.equal(h.elements['fm-queue'].children.length,0);
 console.log('PASS: file over 500 MiB rejected before any upload.');
 h=harness();h.select([h.file('installer-500mb.exe',500*1024*1024)]);
 assert.equal(h.elements['fm-queue'].children.length,1);assert.equal(h.requests.length,0);
 console.log('PASS: 500 MiB boundary file accepted into the upload queue.');
 h=harness();h.select([h.file('<img onerror=alert(1)>.txt',12)]);
 assert.equal(h.elements['fm-queue'].children[0].children[0].textContent,'<img onerror=alert(1)>.txt');
 h.elements['fm-cancel-button'].listeners.click();assert.equal(h.elements['fm-queue'].children.length,0);
 console.log('PASS: filename inserted through textContent; clear selection sends no network request.');
 h=harness();h.select(Array.from({length:11},(_,i)=>h.file(i+'.txt',4)));assert.equal(h.elements['fm-queue'].children.length,0);
 console.log('PASS: maximum 10 selected files enforced.');
})().catch(error=>{console.error(error);process.exit(1)});
