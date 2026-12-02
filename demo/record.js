// Scripted SQL Thunderstorm demo, recorded with Playwright (webm). See README.md.
// Usage: node record.js http://localhost:PORT   -> out/video/<id>.webm + out/events.json
const { chromium } = require('playwright');
const path = require('path');

const BASE = process.argv[2];
const OUT = path.join(__dirname, 'out', 'video');
const W = 1280, H = 760;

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
    colorScheme: 'light', locale: 'fr-FR', timezoneId: 'Europe/Paris',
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

  // 1. Home
  await page.goto(`${BASE}/`);
  await page.mouse.move(W / 2, H / 2);
  await wait(1200);
  await caption('SQL Thunderstorm : un script SQL, exécuté sur plusieurs bases en parallèle', 2600);
  await caption('Les scripts sont stockés dans le navigateur ; on coche ceux à exécuter', 300);
  await useFile('products.sql', 2400);

  // 2. Simple select on Test / Dev
  await execute('Test', ['Dev'], 'Execute : on choisit un groupe, puis les environnements');
  await caption("Pendant l'exécution, chaque base ciblée apparaît « running… »", 0);
  await waitDone(400);
  await caption('Une ligne par base : Test / Dev = 6 bases sur 2 serveurs', 2800);
  await click(page.locator('[data-result-mode="individual"]'), 500);
  await caption('Vue détaillée : un bloc par base, avec sa durée', 2400);
  await click(page.locator('[data-result-mode="grouped"]'), 600);

  // 3. Another group
  await execute('Billing', ['Dev', 'Dev2'], 'Même script, autre groupe : Billing sur Dev et Dev2');
  await waitDone(300);
  await caption('Seules les 3 bases DbBilling répondent ; les bases DbTest ne sont pas touchées', 3200);

  // 4. Several SELECTs in one file
  await caption('Plusieurs SELECT dans un même fichier…', 300);
  await useFile('multi-select.sql', 2600);
  await execute('Test', ['Dev', 'Dev2']);
  await waitDone(300);
  await caption('…un onglet de résultat par SELECT : RESULT 1 = les 2 produits les plus chers', 3000);
  await click(page.locator('[data-result-set="1"]'), 400);
  await caption('RESULT 2 = la table ServerInfo, sur les 9 bases', 3000);

  // 5. Multi update
  await caption('Mise à jour en masse : un UPDATE sur toutes les bases', 300);
  await useFile('update.sql', 2400);
  await execute('Test', ['Dev', 'Dev2']);
  await waitDone(300);
  await caption('Chaque base renvoie son nombre de lignes modifiées', 3200);

  // 6. ALTER: add an index, then drop it
  // list-indexes.sql (a SELECT only) runs right after, to show whether the index exists
  await caption("Changement de schéma : ajout d'un index, suivi d'un script qui liste les index", 300);
  await useFiles(['add-index.sql', 'list-indexes.sql']);
  await caption("Les scripts cochés s'exécutent dans l'ordre de la liste", 1600);
  await execute('Test', ['Dev2']);
  await waitDone(300);
  await click(page.locator('[data-result-file="list-indexes.sql"]'), 400);
  await caption('IX_Products_Name existe sur les 3 bases de Test / Dev2', 3200);
  await caption('…puis suppression de cet index, suivie du même script', 300);
  await useFiles(['drop-index.sql', 'list-indexes.sql']);
  await execute('Test', ['Dev2']);
  await waitDone(300);
  await click(page.locator('[data-result-file="list-indexes.sql"]'), 400);
  await caption("L'index a disparu : il ne reste que la clé primaire", 3000);

  // 7. History (results stored server-side, 7 days by default)
  await caption('Nouveau : chaque exécution est conservée côté serveur (7 jours par défaut)', 300);
  await click(page.locator('a.qs-home', { hasText: 'History' }), 1400);
  await caption('Menu History : toutes les exécutions, la plus récente en haut', 2800);
  const historyLink = (file) => page.locator('[data-history-id]', { hasText: file }).first();
  await caption('Un clic charge une exécution sans recharger la page', 300);
  await click(historyLink('multi-select.sql'), 1600);
  await click(page.locator('details.qs-history-script > summary').first(), 600);
  await caption('Le script exécuté, son statut et sa durée', 2400);
  await click(page.locator('details.qs-history-script > summary').first(), 500);
  await caption("Les mêmes vues que sur l'accueil : un onglet par SELECT…", 300);
  await click(page.locator('[data-result-set="1"]'), 2000);
  await caption('…le mode groupé ou le détail par base', 300);
  await click(page.locator('[data-result-mode="individual"]'), 2200);
  await click(page.locator('[data-result-mode="grouped"]'), 600);
  await click(historyLink('update.sql'), 1400);
  await caption('…et les mêmes exports : CSV, JSON, XLSX ou copie vers Excel / Outlook / Teams', 300);
  for (const label of ['CSV', 'JSON', 'XLSX']) {
    await moveTo(page.locator('.qs-export-group button', { hasText: label }));
    await wait(350);
  }
  await click(page.locator('#copyResultsButton'), 2200);
  await caption('Filtre sur groupe, environnement, fichier ou texte de la requête', 300);
  await type(page.locator('.qs-settings-filter input'), 'UPDATE');
  mark('key'); await page.keyboard.press('Enter');
  await wait(1800);
  await caption('Au-delà de 7 jours, les exécutions sont purgées ; la place occupée est affichée en bas', 2600);

  // 8. Restore an execution into the editor, then run it again
  await caption("Reprendre une exécution : ses scripts remplacent ceux de l'éditeur", 300);
  await click(page.locator('[data-role="history-restore"]:not([data-source])'), 1200);
  await caption('Confirmation : les scripts actuels seront effacés', 2000);
  await click(page.locator('#confirmRestoreButton'), 300);
  await page.waitForURL(`${BASE}/`);
  await page.waitForFunction(() => typeof activeTab !== 'undefined' && activeTab === 'update.sql', null, { timeout: 15000 });
  await caption("Retour à l'accueil : le script est rouvert dans l'éditeur", 2600);
  await click(page.locator('#execute-btn'), 600);
  await caption("Execute est pré-rempli avec le groupe et les environnements d'origine", 2600);
  await click(page.locator('#confirmExecuteButton'), 400);
  await waitDone(300);
  await caption('Même exécution, relancée en deux clics', 2800);
  await caption('En bas de la liste, Clear all efface tous les scripts, après confirmation', 300);
  await click(page.locator('#clear-all-btn'), 1600);
  await click(page.locator('#clearAllConfirmModal .btn-danger'), 1400);

  // 9. Settings
  await caption("La configuration s'édite dans Settings et survit aux redéploiements", 300);
  await click(page.locator('a.qs-home', { hasText: 'Settings' }), 1400);
  await caption('À gauche : groupes et environnements ; à droite : un environnement à la fois', 2600);
  await click(page.locator('.qs-settings-env-link', { hasText: 'Dev2' }).first(), 1000);
  await click(page.locator('details.qs-settings-server > summary').first(), 1000);
  await caption('Serveurs repliables, bases compactes, mots de passe chiffrés', 2600);
  await caption('Le sélecteur Group déplace un environnement vers un autre groupe', 600);
  await moveTo(page.locator('#env-group'));
  await wait(1600);
  await caption('Filtre sur groupe, environnement, serveur ou base', 300);
  await type(page.locator('.qs-settings-filter input'), 'billing');
  mark('key'); await page.keyboard.press('Enter');
  await wait(1800);
  await click(page.locator('.qs-settings-group-link', { hasText: 'Billing' }), 1000);
  await caption('Un groupe = un type de base : on le renomme, le supprime, y ajoute des environnements', 3400);

  await caption('', 600);
  await context.close();
  require('fs').writeFileSync(path.join(__dirname, 'out', 'events.json'), JSON.stringify(events));
  await browser.close();
  console.log('done');
})().catch(e => { console.error(e); process.exit(1); });
