// Scripted SQL Thunderstorm demo, recorded with Playwright (webm). See README.md.
// Usage: node record.js http://localhost:PORT   -> out/video/<id>.webm + out/events.json
const { chromium } = require('playwright');
const path = require('path');

const BASE = process.argv[2];
const OUT = path.join(__dirname, 'out', 'video');
const W = 1280, H = 760;
// Account created in the throwaway instance of the demo (typed masked)
const ACCOUNT = { name: 'alice', password: 'Thunder-Storm-26' };

const FILES = {
  order: ['products.sql', 'multi-select.sql', 'update.sql', 'add-index.sql', 'drop-index.sql', 'list-indexes.sql'],
  files: {
    'products.sql':
      "WAITFOR DELAY '00:00:01.5';\nSELECT DB_NAME() AS [database], COUNT(*) AS products, SUM(Stock) AS stock\nFROM dbo.Products",
    'multi-select.sql':
      "-- Two SELECTs in one file: one result tab each\nSELECT TOP 2 Name, Price FROM dbo.Products ORDER BY Price DESC;\n\nSELECT ServerName, DatabaseName FROM dbo.ServerInfo;",
    'update.sql':
      "UPDATE dbo.Products\nSET Stock = Stock + 10\nWHERE Name = N'Product A';",
    'add-index.sql':
      "CREATE INDEX IX_Products_Name ON dbo.Products (Name);",
    'drop-index.sql':
      "DROP INDEX IX_Products_Name ON dbo.Products;",
    'list-indexes.sql':
      "-- Indexes of dbo.Products\nSELECT name AS [index], type_desc\nFROM sys.indexes\nWHERE object_id = OBJECT_ID(N'dbo.Products') AND name IS NOT NULL;"
  }
};

const overlay = `
(() => {
  // No version number in the video: it would be outdated at the next release. Added as soon as <html> exists (no flash)
  const hideVersion = () => {
    const style = document.createElement('style');
    style.textContent = '.qs-version { visibility: hidden; }';
    document.documentElement.appendChild(style);
  };
  if (document.documentElement) hideVersion();
  else new MutationObserver((_, o) => { if (document.documentElement) { o.disconnect(); hideVersion(); } }).observe(document, { childList: true });
  const install = () => {
    if (document.getElementById('demo-cursor')) return;
    const c = document.createElement('div');
    c.id = 'demo-cursor';
    c.style.cssText = 'position:fixed;z-index:2147483647;width:18px;height:18px;border-radius:50%;background:rgba(255,200,0,.85);border:2px solid #fff;box-shadow:0 0 8px rgba(0,0,0,.6);pointer-events:none;transform:translate(-50%,-50%);left:-50px;top:-50px;transition:width .1s,height .1s';
    document.body.appendChild(c);
    const cap = document.createElement('div');
    cap.id = 'demo-caption';
    cap.style.cssText = 'position:fixed;z-index:2147483646;left:50%;bottom:28px;transform:translateX(-50%);max-width:80%;padding:12px 22px;background:rgba(5,7,10,.92);color:#fff;border:1px solid #4fd1ff;font:600 18px "Space Grotesk",system-ui,sans-serif;letter-spacing:.01em;pointer-events:none;opacity:0;transition:opacity .25s';
    document.body.appendChild(cap);
    window.__demoCaption = (t) => { cap.textContent = t; cap.style.opacity = t ? '1' : '0'; };
    const saved = sessionStorage.getItem('demo-caption'); if (saved) window.__demoCaption(saved);
    document.addEventListener('mousemove', e => { c.style.left = e.clientX + 'px'; c.style.top = e.clientY + 'px'; }, true);
    document.addEventListener('mousedown', () => { c.style.width = c.style.height = '26px'; }, true);
    document.addEventListener('mouseup', () => { c.style.width = c.style.height = '18px'; }, true);
  };
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', install); else install();
})();`;

(async () => {
  const browser = await chromium.launch();
  const context = await browser.newContext({
    colorScheme: 'light', locale: 'en-US', timezoneId: 'Europe/Paris',
    viewport: { width: W, height: H }, recordVideo: { dir: OUT, size: { width: W, height: H } }
  });
  await context.grantPermissions(['clipboard-read', 'clipboard-write'], { origin: BASE });
  await context.addInitScript(overlay);
  await context.addInitScript(files => {
    if (!sessionStorage.getItem('demo-seeded')) {
      localStorage.setItem('sqlthunderstorm.files', JSON.stringify(files));
      sessionStorage.setItem('demo-seeded', '1');
    }
  }, FILES);
  const page = await context.newPage();
  // Virtual authenticator of Chromium: answers the passkey requests without the system dialog
  const cdp = await context.newCDPSession(page);
  await cdp.send('WebAuthn.enable');
  await cdp.send('WebAuthn.addVirtualAuthenticator', {
    options: { protocol: 'ctap2', transport: 'internal', hasResidentKey: true, hasUserVerification: true, isUserVerified: true, automaticPresenceSimulation: true }
  });
  // Sound events (ms since the video started), muxed as clicks/keys afterwards by sound.py
  const t0 = Date.now();
  const events = [];
  const mark = (type) => events.push({ t: Date.now() - t0, type });

  const wait = (ms) => page.waitForTimeout(ms);
  const caption = async (text, ms = 0) => {
    await page.evaluate(t => { sessionStorage.setItem('demo-caption', t); window.__demoCaption && window.__demoCaption(t); }, text);
    if (ms) await wait(ms);
  };
  const moveTo = async (locator) => {
    const box = await locator.boundingBox();
    await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2, { steps: 25 });
    await wait(250);
  };
  const click = async (locator, pause = 700) => {
    await locator.scrollIntoViewIfNeeded();
    await moveTo(locator);
    mark('click'); await page.mouse.down(); await wait(80); await page.mouse.up();
    await wait(pause);
  };
  const setChecked = async (locator, checked, pause = 450) => {
    if ((await locator.isChecked()) !== checked) await click(locator, pause);
  };
  const type = async (locator, text) => {
    await click(locator, 200);
    await locator.fill('');
    for (const ch of text) { mark('key'); await page.keyboard.type(ch); await wait(90); }
    await wait(500);
  };
  const fileItem = (name) => page.locator('li', { has: page.locator(`[data-role="file-link"][data-filename="${name}"]`) });
  // Opens the file in the editor and makes it the only one checked for execution
  const useFile = async (name, pause = 2200) => {
    for (const other of FILES.order) {
      await setChecked(fileItem(other).locator('[data-role="file-select"]'), other === name, 250);
    }
    await click(page.locator(`[data-role="file-link"][data-filename="${name}"]`), pause);
  };
  // Checks exactly these files (they run in list order) and opens each one in the editor
  const useFiles = async (names, pause = 1800) => {
    for (const other of FILES.order) {
      await setChecked(fileItem(other).locator('[data-role="file-select"]'), names.includes(other), 250);
    }
    for (const name of names) {
      await click(page.locator(`[data-role="file-link"][data-filename="${name}"]`), pause);
    }
  };
  const execute = async (group, envs, label) => {
    await click(page.locator('#execute-btn'), 900);
    if (label) await caption(label, 700);
    await click(page.locator(`[data-role="exec-group"][value="${group}"]`), 600);
    const all = await page.locator(`[data-role="exec-env"][data-group="${group}"]`).all();
    for (const box of all) {
      await setChecked(box, envs.includes(await box.getAttribute('value')));
    }
    await click(page.locator('#confirmExecuteButton'), 400);
  };
  const waitDone = async (ms = 1800) => {
    await page.waitForFunction(() => typeof isExecuting !== 'undefined' && !isExecuting && lastResults.length > 0, null, { timeout: 30000 });
    await wait(ms);
  };

  // Opens a page of the Settings menu of the header
  const openSettings = async (controller, pause = 1400) => {
    await click(page.locator('#settingsMenuButton'), 700);
    await click(page.locator(`#settingsMenuButton + ul a[href$="/${controller}"]`), pause);
  };

  // 1. Home
  await page.goto(`${BASE}/en`);
  await page.mouse.move(W / 2, H / 2);
  await wait(1200);
  await caption('SQL Thunderstorm: one SQL script, run on many databases in parallel', 2600);
  await caption('Scripts are stored in the browser; tick the ones to run', 300);
  await useFile('products.sql', 2400);

  // 2. Simple select on Test / Dev
  await execute('Test', ['Dev'], 'Execute: pick a group, then its environments');
  await caption("While running, every target database shows “running…”", 0);
  await waitDone(400);
  await caption('One row per database: Test / Dev = 6 databases on 2 servers', 2800);
  await click(page.locator('[data-result-mode="individual"]'), 500);
  await caption('Detail view: one block per database, with its duration', 2400);
  await click(page.locator('[data-result-mode="grouped"]'), 600);

  // 3. Another group
  await execute('Billing', ['Dev', 'Dev2'], 'Same script, another group: Billing on Dev and Dev2');
  await waitDone(300);
  await caption('Only the 3 DbBilling databases answer; the DbTest ones are not touched', 3200);

  // 4. Several SELECTs in one file
  await caption('Several SELECTs in one file…', 300);
  await useFile('multi-select.sql', 2600);
  await execute('Test', ['Dev', 'Dev2']);
  await waitDone(300);
  await caption('…one result tab per SELECT: RESULT 1 = the 2 most expensive products', 3000);
  await click(page.locator('[data-result-set="1"]'), 400);
  await caption('RESULT 2 = the ServerInfo table, on all 9 databases', 3000);

  // 5. Multi update
  await caption('Bulk update: one UPDATE on every database', 300);
  await useFile('update.sql', 2400);
  await execute('Test', ['Dev', 'Dev2']);
  await waitDone(300);
  await caption('Each database reports its number of affected rows', 3200);

  // 6. ALTER: add an index, then drop it
  // list-indexes.sql (a SELECT only) runs right after, to show whether the index exists
  await caption("Schema change: add an index, then run a script that lists the indexes", 300);
  await useFiles(['add-index.sql', 'list-indexes.sql']);
  await caption("Ticked scripts run in the order of the list", 1600);
  await execute('Test', ['Dev2']);
  await waitDone(300);
  await click(page.locator('[data-result-file="list-indexes.sql"]'), 400);
  await caption('IX_Products_Name exists on the 3 databases of Test / Dev2', 3200);
  await caption('…then drop that index, followed by the same script', 300);
  await useFiles(['drop-index.sql', 'list-indexes.sql']);
  await execute('Test', ['Dev2']);
  await waitDone(300);
  await click(page.locator('[data-result-file="list-indexes.sql"]'), 400);
  await caption("The index is gone: only the primary key is left", 3000);

  // 7. History (results stored server-side, 7 days by default)
  await caption('Every execution is kept on the server (7 days by default)', 300);
  await click(page.locator('a.qs-nav-link', { hasText: 'History' }), 1400);
  await caption('History: every execution, most recent first', 2800);
  const historyLink = (file) => page.locator('[data-history-id]', { hasText: file }).first();
  await caption('One click loads an execution without reloading the page', 300);
  await click(historyLink('multi-select.sql'), 1600);
  await click(page.locator('details.qs-history-script > summary').first(), 600);
  await caption('The script that ran, its status and its duration', 2400);
  await click(page.locator('details.qs-history-script > summary').first(), 500);
  await caption("Same views as on Home: one tab per SELECT…", 300);
  await click(page.locator('[data-result-set="1"]'), 2000);
  await caption('…grouped, or detailed per database', 300);
  await click(page.locator('[data-result-mode="individual"]'), 2200);
  await click(page.locator('[data-result-mode="grouped"]'), 600);
  await click(historyLink('update.sql'), 1400);
  await caption('…and the same exports: CSV, JSON, XLSX, or copy to Excel / Outlook / Teams', 300);
  for (const label of ['CSV', 'JSON', 'XLSX']) {
    await moveTo(page.locator('.qs-export-group button', { hasText: label }));
    await wait(350);
  }
  await click(page.locator('#copyResultsButton'), 2200);
  await caption('Filter by group, environment, file or query text', 300);
  await type(page.locator('.qs-settings-filter input'), 'UPDATE');
  mark('key'); await page.keyboard.press('Enter');
  await wait(1800);
  await caption('Executions older than 7 days are purged; the disk space used is shown at the bottom', 2600);

  // 8. Restore an execution into the editor, then run it again
  await caption("Reopen an execution: its scripts replace those of the editor", 300);
  await click(page.locator('[data-role="history-restore"]:not([data-source])'), 1200);
  await caption('Confirmation: the current scripts will be replaced', 2000);
  await click(page.locator('#confirmRestoreButton'), 300);
  await page.waitForURL(/\/en\/?(Home.*)?$/);
  await page.waitForFunction(() => typeof activeTab !== 'undefined' && activeTab === 'update.sql', null, { timeout: 15000 });
  await caption("Back to Home: the script is open in the editor again", 2600);
  await click(page.locator('#execute-btn'), 600);
  await caption("Execute is prefilled with the original group and environments", 2600);
  await click(page.locator('#confirmExecuteButton'), 400);
  await waitDone(300);
  await caption('Same execution, run again in two clicks', 2800);
  await caption('At the bottom of the list, Clear all deletes every script, after confirmation', 300);
  await click(page.locator('#clear-all-btn'), 1600);
  await click(page.locator('#clearAllConfirmModal .btn-danger'), 1400);

  // 9. Settings
  await caption("The configuration is edited in Settings and survives redeployments", 300);
  await openSettings('Settings');
  await caption('Left: groups and environments; right: one environment at a time', 2600);
  await click(page.locator('.qs-settings-env-link', { hasText: 'Dev2' }).first(), 1000);
  // The only server of an environment is already open: close it, then open it again
  const server = page.locator('details.qs-settings-server').first();
  await caption('Collapsible servers, compact databases, encrypted passwords', 1200);
  await click(server.locator('> summary'), 1000);
  if (!(await server.evaluate(d => d.open))) await click(server.locator('> summary'), 1400);
  await caption('The engine is chosen per server: SQL Server, ClickHouse, PostgreSQL, MySQL or Oracle', 300);
  await moveTo(page.locator('select.qs-settings-engine').first());
  await wait(2800);
  await caption('The Group selector moves an environment to another group', 600);
  await moveTo(page.locator('#env-group'));
  await wait(1600);
  await caption('Filter by group, environment, server or database', 300);
  await type(page.locator('.qs-settings-filter input'), 'billing');
  mark('key'); await page.keyboard.press('Enter');
  await wait(1800);
  await click(page.locator('.qs-settings-group-link', { hasText: 'Billing' }), 1000);
  await caption('A group = one kind of database: rename it, delete it, add environments to it', 3400);

  // 10. Accounts and passkeys
  await caption('Sign-in is optional: without an account, the application is public', 300);
  await openSettings('Users', 2400);
  await caption('The first account is an Admin: creating it turns the sign-in on', 300);
  await type(page.locator('#user-name'), ACCOUNT.name);
  await type(page.locator('#user-password'), ACCOUNT.password);
  await caption('The password is typed twice, and stored hashed', 300);
  await type(page.locator('#user-password-confirmation'), ACCOUNT.password);
  await click(page.locator('form[action$="/Users/Save"] button[type="submit"]'), 1200);
  await page.waitForURL(/\/Account\/Login/);
  await caption('Every page now asks to sign in', 1600);
  await type(page.locator('#Username'), ACCOUNT.name);
  await type(page.locator('#Password'), ACCOUNT.password);
  await click(page.locator('#loginSubmit'), 1200);
  await page.waitForSelector('#currentUser');
  await caption('Two roles: an Admin can do everything, a User has no access to Settings', 3200);
  await caption('Passkeys: sign in with a fingerprint, a face, a PIN or a security key', 300);
  await type(page.locator('#passkeyName'), 'Work laptop');
  await click(page.locator('#passkeyAdd'), 1000);
  await page.waitForSelector('[data-role="passkey-row"]');
  await page.locator('#passkeyAddForm').scrollIntoViewIfNeeded();
  await caption('The passkey is added to the account', 2600);
  await caption('Sign out, then sign in again without typing a password', 300);
  await click(page.locator('#logoutButton'), 1400);
  await click(page.locator('#passkeySignIn'), 1200);
  await page.waitForSelector('#currentUser');
  await caption('Signed in with the passkey', 2600);

  // 11. Languages
  await caption('The interface is available in English and French', 300);
  await click(page.locator('#languageButton'), 2600);

  await caption('', 600);
  await context.close();
  require('fs').writeFileSync(path.join(__dirname, 'out', 'events.json'), JSON.stringify(events));
  await browser.close();
  console.log('done');
})().catch(e => { console.error(e); process.exit(1); });
