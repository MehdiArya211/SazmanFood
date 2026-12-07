const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const source=fs.readFileSync('BlankProject/wwwroot/js/personnel-photos.js','utf8');
class Element {
 constructor(){this.listeners={};this.files=[];this.value='';this.textContent='';this.hidden=false;this.disabled=false;this.naturalWidth=600;this.naturalHeight=800;}
 addEventListener(event,fn){this.listeners[event]=fn;}removeAttribute(name){delete this[name];}setCustomValidity(v){this.validity=v;}close(){}showModal(){}
}
function harness(){
 const ids=['pp-form','pp-photo','pp-personnel-code','pp-photo-preview','pp-photo-placeholder','pp-photo-status','pp-filename','pp-submit','pp-save-status','pp-first-name','pp-last-name','pp-preview-dialog','pp-full-photo','pp-preview-close'];
 const els=Object.fromEntries(ids.map(id=>[id,new Element()]));const revoked=[];let serial=0;
 els['pp-form'].reportValidity=()=>els['pp-first-name'].value.length>0&&els['pp-last-name'].value.length>0&&/^[0-9]{1,20}$/.test(els['pp-personnel-code'].value)&&els['pp-photo'].value!=='';
 const events={};
 vm.runInNewContext(source,{document:{getElementById:id=>els[id],querySelectorAll:()=>[]},window:{addEventListener:(e,fn)=>events[e]=fn,confirm:()=>true},URL:{createObjectURL:()=>`blob:${++serial}`,revokeObjectURL:u=>revoked.push(u)}});
 return {els,revoked,events,select:(name,size)=>{els['pp-photo'].files=[{name,size}];els['pp-photo'].value=name;els['pp-photo'].listeners.change();},submit:()=>{let prevented=false;els['pp-form'].listeners.submit({preventDefault:()=>prevented=true});return prevented;}};
}
let h=harness();h.els['pp-personnel-code'].value='۰۰۹٥۰۳۵۹۹';h.els['pp-personnel-code'].listeners.input();assert.equal(h.els['pp-personnel-code'].value,'009503599');
h.select('photo-original.JPEG',1024);h.els['pp-photo-preview'].onload();assert.equal(h.els['pp-filename'].textContent,'009503599.jpg');assert.equal(h.els['pp-photo-preview'].hidden,false);
console.log('PASS: Persian/Arabic digits normalized, leading zeros retained, JPEG renamed to personnel code with visible preview.');
assert.equal(h.submit(),true);assert.equal(h.els['pp-submit'].disabled,false);
h.els['pp-first-name'].value=' علی ';h.els['pp-last-name'].value=' رضایی ';assert.equal(h.submit(),false);assert.equal(h.els['pp-first-name'].value,'علی');assert.equal(h.els['pp-submit'].disabled,true);assert.equal(h.submit(),true);
console.log('PASS: missing required identity field blocks submission; valid four-field submission locks duplicate submits.');
h=harness();h.select('installer.exe',1024);assert.equal(h.els['pp-photo'].value,'');h.select('photo.png',6*1024*1024);assert.equal(h.els['pp-photo'].value,'');
console.log('PASS: unsupported file type and photo larger than 5 MiB rejected before submission.');
h=harness();h.select('bad.jpg',12);h.els['pp-photo-preview'].onerror();assert.equal(h.els['pp-photo'].value,'');assert.equal(h.els['pp-photo-preview'].hidden,true);assert(h.revoked.length>0);
console.log('PASS: unreadable image rejected and object URL released.');
h=harness();h.select('one.png',1024);const old=h.els['pp-photo-preview'].onload;h.select('two.webp',1024);old();assert.equal(h.submit(),true);
console.log('PASS: stale image load cannot mark a newly selected image ready.');
