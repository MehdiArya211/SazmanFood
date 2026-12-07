const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const source=fs.readFileSync('BlankProject/wwwroot/js/food-ticket-print.js','utf8');
function setup({ok=true,html='<meta name="food-ticket-document" content="ready">',delay=3}={}) {
 const calls=[],timers=[];let frame,removed=0,prints=0;
 const win={location:{assign:url=>calls.push(['logout',url])},setTimeout:(fn,ms)=>{timers.push({fn,ms});return timers.length},clearTimeout:()=>{}};
 const doc={body:{appendChild:f=>{frame=f;queueMicrotask(()=>f.onload());}},createElement:()=>({setAttribute(){},style:{},remove(){removed++},contentWindow:{document:{fonts:{ready:Promise.resolve()}},addEventListener:(name,fn)=>calls.push(['listener',name,fn]),matchMedia:()=>({addEventListener(){}}),focus(){},print(){prints++}}})};
 class Parser{parseFromString(s){return {querySelector:q=>s.includes('food-ticket-document')?(q.includes('delay')?{content:delay}:{}):null,querySelectorAll:()=>[],documentElement:{outerHTML:s}}}}
 class Data{constructor(){this.values={}}set(k,v){this.values[k]=v}}
 const context={window:win,document:doc,FormData:Data,DOMParser:Parser,fetch:async(url,options)=>{calls.push(['fetch',url,options]);return {ok,status:ok?200:500,text:async()=>html}},console};
 vm.runInNewContext(source,context);const button={textContent:'چاپ',disabled:false},status={textContent:''};
 return {calls,timers,button,status,run:()=>win.FoodTicketPrint.run({action:'/PrintPreview'},[10],button,status,'/Logout'),frame:()=>frame,prints:()=>prints,removed:()=>removed};
}
(async()=>{
 let h=setup();await h.run();await new Promise(r=>setImmediate(r));await h.run();
 assert.equal(h.prints(),1);assert.equal(h.calls.filter(c=>c[0]==='fetch').length,1);assert(h.frame());assert.equal(h.button.disabled,true);
 const done=h.calls.find(c=>c[0]==='listener'&&c[1]==='afterprint')[2];done();done();
 const exits=h.timers.filter(t=>t.ms===3000);assert.equal(exits.length,1);exits[0].fn();
 assert.deepEqual(h.calls.filter(c=>c[0]==='logout'),[['logout','/Logout']]);
 console.log('PASS: one in-page print job, duplicate click suppressed, logout once after configured delay.');
 h=setup({ok:false,html:JSON.stringify({message:'خطای قالب؛ شناسه ABC'})});await h.run();
 assert.equal(h.frame(),undefined);assert.equal(h.prints(),0);assert.equal(h.button.disabled,false);assert(h.status.textContent.includes('ABC'));assert.equal(h.timers.length,0);
 console.log('PASS: server 500 shown in original page, no print frame, no logout and no automatic retry.');
 h=setup({html:'<html>login or error page</html>'});await h.run();assert.equal(h.frame(),undefined);assert.equal(h.prints(),0);
 console.log('PASS: redirects/login/error HTML cannot be sent to the printer.');
 h=setup({ok:false,html:'<html>500 error</html>'});await h.run();assert(!h.status.textContent.includes('<html>'));assert(h.status.textContent.includes('500'));
 console.log('PASS: HTML error body is not injected into the user page.');
})().catch(error=>{console.error(error);process.exit(1)});
