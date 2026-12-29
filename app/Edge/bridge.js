// Invoked only on an official community settings page. Session data stays here.
async function steamBlue(op) {
    const origin = "https://steamcommunity.com";
    const valid = u => u.origin === origin &&
        /^\/(?:(?:id|profiles)\/[^/]+|my)\/edit\/settings\/?$/i.test(u.pathname);
    if (!valid(location)) return {error:"login"};
    let posted = false;
    const ctrl = new AbortController();
    const timeout = setTimeout(() => ctrl.abort(), 13000);
    try {
        // Always read fresh, including immediately before writing. Parse in an inert template.
        const page = await fetch(origin + "/my/edit/settings", {
            credentials:"same-origin", cache:"no-store", signal:ctrl.signal
        });
        if (!page.ok) return {error:page.status===408 || page.status>=500 ? "preflight" : "denied"};
        if (!valid(new URL(page.url))) return {error:"login"};
        const template = document.createElement("template");
        template.innerHTML = await page.text();
        const root = template.content;
        const readJSON = (sel,attr) => JSON.parse(root.querySelector(sel)?.getAttribute(attr) || "null");
        const p = readJSON("#profile_edit_config","data-profile-edit")?.Privacy;
        const settings = p?.PrivacySettings;
        const info = readJSON("#application_config","data-userinfo");
        const scripts = [...root.querySelectorAll('script:not([src])')].map(x => x.textContent).join("\n");
        const id = String(info?.steamid || scripts.match(/\bg_steamID\s*=\s*["'](\d{17})["']/)?.[1] || "");
        const game = settings?.PrivacyOwnedGames;
        const play = settings?.PrivacyPlaytime;
        if (!/^7656119\d{10}$/.test(id) || ![1,2,3].includes(game) || ![1,2,3].includes(play) ||
            ![1,2,3].includes(settings.PrivacyProfile) || !Number.isInteger(p.eCommentPermission))
            return {error:"format"};
        if (op.action === "read") return {id, game, play};
        if (op.action !== "write" || id !== op.id) return {error:"account"};
        if (op.from !== game || op.play !== play || ![1,2,3].includes(op.to) ||
            (op.to !== 1 && game !== 1)) return {error:"changed"};
        const csrf = scripts.match(/\bg_sessionID\s*=\s*["']([a-zA-Z0-9_-]+)["']/)?.[1] ||
            (typeof g_sessionID === 'string' ? g_sessionID : null) ||
            document.cookie.match(/(?:^|;\s*)sessionid=([a-zA-Z0-9_-]+)/)?.[1];
        if (!csrf) return {error:"login"};
        settings.PrivacyOwnedGames = op.to;
        // Steam normally retains the underlying playtime checkbox. Restore if it normalized it.
        if (op.to !== 1 && [1,2,3].includes(op.restorePlay)) settings.PrivacyPlaytime = op.restorePlay;
        const body = new FormData();
        body.append("sessionid",csrf);
        body.append("Privacy",JSON.stringify(settings));
        body.append("eCommentPermission",String(p.eCommentPermission));
        posted = true;
        const response = await fetch(origin + "/profiles/" + id + "/ajaxsetprivacy/", {
            method:"POST", credentials:"same-origin", redirect:"error", body, signal:ctrl.signal
        });
        if (response.status===408 || response.status>=500) return {error:"network"};
        if (!response.ok || Number((await response.json()).success) !== 1) return {error:"rejected"};
        return {id,game:op.to,play:settings.PrivacyPlaytime};
    } catch (e) { return {error:posted ? "network" : e instanceof SyntaxError ? "format" : "preflight"}; }
    finally { clearTimeout(timeout); }
}
