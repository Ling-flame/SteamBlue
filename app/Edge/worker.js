importScripts("bridge.js");
let port, tabId;
const url = "https://steamcommunity.com/my/edit/settings";
const badge = text => chrome.action.setBadgeText({text});
async function release() {
    const id = tabId;
    tabId = null;
    if (id == null) return;
    try {
        const t = await chrome.tabs.get(id);
        if (!t.active && t.url && /^https:\/\/steamcommunity\.com\/.*\/edit\/settings/.test(t.url))
            await chrome.tabs.remove(id);
    } catch {}
}
async function request(op) {
    if (op.action === 'close') { await release(); return; }
    if (op.action !== "read" && op.action !== "write") return {error:"format"};
    if (tabId == null) tabId = (await chrome.tabs.create({url, active:false})).id;
    for (let n=0;n<100;n++) {
        const tab = await chrome.tabs.get(tabId);
        if (tab.status === 'complete' && tab.url && tab.url !== "about:blank") {
            if (!/^https:\/\/steamcommunity\.com\/.*\/edit\/settings/.test(tab.url)) {
                if (tab.url.startsWith('https://steamcommunity.com/login/')) {
                    await chrome.tabs.update(tabId,{active:true});
                    tabId = null;
                    return {error:"login"};
                }
                return {error:"preflight"};
            }
            const result = await chrome.scripting.executeScript({
                target:{tabId},func:steamBlue,args:[op]
            });
            return result[0].result || {error:"format"};
        }
        await new Promise(resolve => setTimeout(resolve,150));
    }
    return {error:"preflight"};
}
chrome.action.onClicked.addListener(() => {
    if (port) {badge('ON'); return;}
    port = chrome.runtime.connectNative('local.steamblue.tray');
    const connection = port;
    badge("ON");
    connection.onMessage.addListener(async op => {
        let reply;
        try { reply = await request(op); } catch {reply={error:"network"};}
        if (reply && connection === port) connection.postMessage(reply);
    });
    connection.onDisconnect.addListener(() => {
        badge(chrome.runtime.lastError ? "!" : "");
        port = null;
        release();
    });
});
