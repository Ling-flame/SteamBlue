const vm=require("node:vm"),fs=require("node:fs"),assert=require("node:assert/strict"),crypto=require("node:crypto");
const dir="app/Edge/";
const manifest=JSON.parse(fs.readFileSync(dir+"manifest.json","utf8"));
const id=crypto.createHash('sha256').update(Buffer.from(manifest.key,'base64')).digest('hex').slice(0,32).replace(/./g,x=>'abcdefghijklmnop'[parseInt(x,16)]);
for(const f of ['src/Bridge.cs','app/EdgeHost.ps1']) assert(fs.readFileSync(f,'utf8').includes('chrome-extension://'+id+'/'));
let click,onmessage,disconnected,created=0,removed=0,reply=[];
const chrome={
    action:{setBadgeText(){},onClicked:{addListener(f){click=f}}},
    runtime:{connectNative(name){
        assert.equal(name,'local.steamblue.tray');
        return {postMessage:r=>reply.push(r),onMessage:{addListener(f){onmessage=f}},onDisconnect:{addListener(f){disconnected=f}}};
    }},
    tabs:{
        create:async ({active,url})=>{assert.equal(active,false);assert.equal(url,"https://steamcommunity.com/my/edit/settings");return {id:++created}},
        get:async id=>({id,status:"complete",active:false,url:"https://steamcommunity.com/id/fixture/edit/settings"}),
        remove:async id=>{assert.equal(id,created);removed++}
    },
    scripting:{executeScript:async ({func,args})=>{assert.equal(func.name,'steamBlue');return [{result:args[0].action}]}}
};
const context=vm.createContext({chrome,importScripts:f=>vm.runInContext(fs.readFileSync(dir+f,"utf8"),context)});
vm.runInContext(fs.readFileSync(dir+"worker.js","utf8"),context);
(async()=>{
    click();
    for(const action of ['read','write','read','close'])await onmessage({action});
    assert.deepEqual(reply,['read','write','read']);assert.equal(created,1);assert.equal(removed,1);
    disconnected();
    console.log("PASS Edge extension ID, IPC path and background tab lifetime (mock)");
})().catch(e=>{console.error(e);process.exitCode=1});
