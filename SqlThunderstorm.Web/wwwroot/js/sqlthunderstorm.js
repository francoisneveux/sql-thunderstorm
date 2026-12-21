// SQL Thunderstorm - Client-side JavaScript

let monacoEditor = null;
let currentFilename = null;
let fileToDeleteName = null;

const FILES_STORAGE_KEY = 'sqlthunderstorm.files';
const openTabs = [];       // ordered list of open filenames
const models = {};         // filename -> Monaco model
let activeTab = null;      // currently visible filename

// Modal helpers
function showError(message) {
    document.getElementById('errorMessage').textContent = message;
    const modal = new bootstrap.Modal(document.getElementById('errorModal'));
    modal.show();
}

function showSuccess(message) {
    document.getElementById('successMessage').textContent = message;
    const modal = new bootstrap.Modal(document.getElementById('successModal'));
    modal.show();
}

function showInfo(message) {
    document.getElementById('infoMessage').textContent = message;
    const modal = new bootstrap.Modal(document.getElementById('infoModal'));
    modal.show();
}

// ── Texts ────────────────────────────────────────────────────
// This file holds no user-visible text: each page renders the "client" node of its translation file
// (locales/<language>/<page>.json, i18n.Home().Client.ToObject()) as <script type="application/json" data-role="i18n">,
// in the language of the page. message() fills its {{placeholders}}; nouns have a _one and an _other form.
let clientTextCache = null;

function clientTexts() {
    if (!clientTextCache) {
        clientTextCache = {};
        document.querySelectorAll('[data-role="i18n"]').forEach(element => Object.assign(clientTextCache, JSON.parse(element.textContent)));
    }
    return clientTextCache;
}

// message('fileExists', { file: 'a.sql' }): the text "fileExists" with {{file}} replaced
function message(name, values = {}) {
    let text = clientTexts()[name] ?? name;
    for (const [key, value] of Object.entries(values)) {
        text = text.split(`{{${key}}}`).join(String(value));
    }
    return text;
}

// quantity(3, 'rowNoun') → "3 rows": count + the form of the noun for the CLDR plural category of the count in the
// page language (rowNoun_one, rowNoun_many: "1000000 de lignes" in French…), like i18next; rowNoun_other otherwise
function quantity(count, noun) {
    const texts = clientTexts();
    const category = new Intl.PluralRules(document.documentElement.lang).select(count);
    return `${count} ${texts[`${noun}_${category}`] ?? texts[`${noun}_other`] ?? noun}`;
}

// URL rendered on <body> by the server, with the language prefix (data-home-url, data-execution-url)
function clientUrl(name) {
    return document.body.dataset[name] ?? '/';
}

// Language menu (_Layout): the choice is kept in localStorage, then the link opens the page in that language.
// The _Layout head script redirects every page to the saved language (URL prefix /en, /fr).
function initLanguageMenu() {
    document.querySelectorAll('[data-role="language-option"]').forEach(link => {
        link.addEventListener('click', () => {
            try { localStorage.setItem('sqlthunderstorm.lang', link.dataset.lang); } catch (e) { /* storage unavailable */ }
        });
    });
}

// localStorage file store
function loadFileStore() {
    try {
        const raw = localStorage.getItem(FILES_STORAGE_KEY);
        if (!raw) return { order: [], files: {} };
        const store = JSON.parse(raw);
        if (!store || !Array.isArray(store.order) || typeof store.files !== 'object' || store.files === null) {
            return { order: [], files: {} };
        }
        return store;
    } catch (error) {
        console.error('Error reading files from localStorage:', error);
        return { order: [], files: {} };
    }
}

function saveFileStore(store) {
    localStorage.setItem(FILES_STORAGE_KEY, JSON.stringify(store));
}

function isValidFilename(filename) {
    return /^[a-zA-Z0-9_.-]+\.sql$/i.test(filename);
}

// Theme handling
function getSystemTheme() {
    return window.matchMedia('(prefers-color-scheme: light)').matches ? 'light' : 'dark';
}

function resolveTheme(theme) {
    return theme === 'system' ? getSystemTheme() : theme;
}

function applyTheme(theme) {
    const resolved = resolveTheme(theme);
    document.documentElement.setAttribute('data-theme', resolved);
    document.documentElement.setAttribute('data-theme-pref', theme); // drives the active toggle button (CSS)
    if (monacoEditor && window.monaco) {
        monaco.editor.setTheme(resolved === 'light' ? 'vs' : 'vs-dark');
    }
}

function initTheme() {
    const savedTheme = localStorage.getItem('sqlthunderstorm.theme') || 'system';
    applyTheme(savedTheme);
    document.querySelectorAll('[data-theme-btn]').forEach(btn => {
        btn.addEventListener('click', () => {
            const theme = btn.dataset.themeBtn;
            applyTheme(theme);
            localStorage.setItem('sqlthunderstorm.theme', theme);
        });
    });
    window.matchMedia('(prefers-color-scheme: dark)').addEventListener('change', () => {
        const saved = localStorage.getItem('sqlthunderstorm.theme') || 'system';
        if (saved === 'system') applyTheme('system');
    });
}

// ── Resizable side panels ────────────────────────────────────
// Every handle rendered by Views/Shared/_PanelResizer.cshtml ([data-role="panel-resizer"], data-panel = <name>)
// resizes the panel #<name>-panel through the document CSS variable --qs-panel-width-<name>, read by the panel's
// CSS and saved in localStorage sqlthunderstorm.panelWidth.<name> (applied before the first paint by the _Layout head
// script). Drag the handle, or arrow keys on it (Shift = bigger steps); double-click resets to the CSS default.
const PANEL_MIN_WIDTH = 200;

function initPanelResizers() {
    document.querySelectorAll('[data-role="panel-resizer"]').forEach(initPanelResizer);
}

function initPanelResizer(resizer) {
    const name = resizer.dataset.panel;
    const panel = document.getElementById(`${name}-panel`);
    if (!panel) return;
    const root = document.documentElement;
    const variable = `--qs-panel-width-${name}`;
    const storageKey = `sqlthunderstorm.panelWidth.${name}`;

    const clamp = width => {
        const max = Math.max(PANEL_MIN_WIDTH, Math.min(700, Math.round(window.innerWidth * 0.6)));
        return Math.round(Math.min(max, Math.max(PANEL_MIN_WIDTH, width)));
    };
    const apply = width => root.style.setProperty(variable, `${width}px`);
    const save = width => {
        try { localStorage.setItem(storageKey, String(width)); } catch (e) { /* storage unavailable */ }
    };

    resizer.addEventListener('pointerdown', event => {
        if (event.button !== 0) return;
        event.preventDefault();
        const startX = event.clientX;
        const startWidth = panel.getBoundingClientRect().width;
        let width = startWidth;
        resizer.setPointerCapture(event.pointerId);
        resizer.classList.add('is-dragging');
        document.body.classList.add('qs-resizing');

        const onMove = moveEvent => {
            width = clamp(startWidth + moveEvent.clientX - startX);
            apply(width);
        };
        const onUp = () => {
            resizer.removeEventListener('pointermove', onMove);
            resizer.removeEventListener('pointerup', onUp);
            resizer.removeEventListener('pointercancel', onUp);
            resizer.classList.remove('is-dragging');
            document.body.classList.remove('qs-resizing');
            save(width);
        };
        resizer.addEventListener('pointermove', onMove);
        resizer.addEventListener('pointerup', onUp);
        resizer.addEventListener('pointercancel', onUp);
    });

    resizer.addEventListener('keydown', event => {
        const step = event.shiftKey ? 64 : 16;
        const delta = event.key === 'ArrowLeft' ? -step : event.key === 'ArrowRight' ? step : 0;
        if (delta === 0) return;
        event.preventDefault();
        const width = clamp(panel.getBoundingClientRect().width + delta);
        apply(width);
        save(width);
    });

    resizer.addEventListener('dblclick', () => {
        root.style.removeProperty(variable);
        try { localStorage.removeItem(storageKey); } catch (e) { /* storage unavailable */ }
    });
}

// Tab switching (FILES / RESULTS)
function switchTab(name) {
    const store = loadFileStore();
    const hasFiles = store.order.length > 0;
    document.querySelectorAll('[data-tab]').forEach(t => {
        t.classList.toggle('active', t.dataset.tab === name);
    });
    document.querySelectorAll('[data-tab-content]').forEach(el => {
        const match = el.dataset.tabContent === name && (el.dataset.tabContent !== 'file' || hasFiles);
        el.classList.toggle('is-hidden', !match);
    });
}

// Initialize the application
document.addEventListener('DOMContentLoaded', function () {
    initTheme();
    initLanguageMenu();
    restoredSession = takeRestoredSession();
    loadFiles();
    applyRestoredSelection();
    initHistory();
    initBrowseDatabases();
    initPasskeyForms();
    initPanelResizers();

    if (window.aspnetValidation) {
        const v = new aspnetValidation.ValidationService();
        v.bootstrap();
    }
});

// Load files list
function loadFiles() {
    const store = loadFileStore();
    renderFilesList(store.order);
}

// Render sidebar files list
function renderFilesList(files) {
    const filesList = document.getElementById('files-list');
    if (!filesList) return;

    const template = document.getElementById('file-item-template');
    filesList.innerHTML = '';

    files.forEach(file => {
        const li = template.content.cloneNode(true);

        const link = li.querySelector('[data-role="file-link"]');
        link.textContent = file;
        link.dataset.filename = file;
        link.title = file; // full name when truncated with an ellipsis
        link.addEventListener('click', function (e) {
            e.preventDefault();
            openFile(file);
        });

        li.querySelector('[data-role="file-up"]').addEventListener('click', () => moveFileUp(file));
        li.querySelector('[data-role="file-down"]').addEventListener('click', () => moveFileDown(file));
        li.querySelector('[data-role="file-delete"]').addEventListener('click', () => deleteFile(file));

        filesList.appendChild(li);
    });

    // The editor is shown while the FILES tab is active (the default, server-rendered), unless there is no script
    const editorArea = document.querySelector('[data-tab-content="file"]');
    const fileTab = document.querySelector('[data-tab="file"]');
    if (editorArea && fileTab) {
        editorArea.classList.toggle('is-hidden', files.length === 0 || !fileTab.classList.contains('active'));
    }
}

// ── Editor tabs ──────────────────────────────────────────────

function openFile(filename) {
    if (!monacoEditor || !window.monaco) return;

    if (!openTabs.includes(filename)) {
        const store = loadFileStore();
        const content = store.files[filename] ?? '';
        const model = monaco.editor.createModel(content, 'sql');
        model.onDidChangeContent(() => scheduleAutosave(filename));
        models[filename] = model;
        openTabs.push(filename);
    }

    switchToFile(filename);
    updateCurrentFileDisplay(filename);
    renderEditorTabs();
}

// ── Autosave ─────────────────────────────────────────────────
// Editor content is written to localStorage 500 ms after the last change, and immediately
// when a tab is closed, before an execution, or when the page is left.
const AUTOSAVE_DELAY_MS = 500;
const autosaveTimers = {};

function scheduleAutosave(filename) {
    clearTimeout(autosaveTimers[filename]);
    autosaveTimers[filename] = setTimeout(() => saveEditorContent(filename), AUTOSAVE_DELAY_MS);
}

function saveEditorContent(filename) {
    clearTimeout(autosaveTimers[filename]);
    delete autosaveTimers[filename];
    const model = models[filename];
    const store = loadFileStore();
    // Never resurrect a file deleted in the meantime
    if (model && store.files[filename] !== undefined && store.files[filename] !== model.getValue()) {
        store.files[filename] = model.getValue();
        saveFileStore(store);
    }
}

function flushAutosave() {
    Object.keys(autosaveTimers).forEach(saveEditorContent);
}

window.addEventListener('pagehide', flushAutosave);
document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'hidden') flushAutosave();
});

function switchToFile(filename) {
    if (!openTabs.includes(filename)) return;
    const model = models[filename];
    if (model && monacoEditor) {
        monacoEditor.setModel(model);
    }
    activeTab = filename;
    renderEditorTabs();
}

function closeTab(filename) {
    const idx = openTabs.indexOf(filename);
    if (idx === -1) return;

    saveEditorContent(filename);
    openTabs.splice(idx, 1);
    if (models[filename]) {
        models[filename].dispose();
        delete models[filename];
    }

    if (activeTab === filename) {
        activeTab = openTabs[Math.min(idx, openTabs.length - 1)] ?? null;
        if (activeTab && models[activeTab]) {
            monacoEditor.setModel(models[activeTab]);
        }
    }

    if (openTabs.length === 0) {
        currentFilename = null;
        updateCurrentFileDisplay('');
    } else {
        updateCurrentFileDisplay(activeTab);
    }

    renderEditorTabs();
}

function renderEditorTabs() {
    const container = document.getElementById('editor-tabs');
    if (!container) return;
    container.innerHTML = '';

    openTabs.forEach(filename => {
        const tab = document.createElement('div');
        tab.className = 'qs-editor-tab' + (filename === activeTab ? ' active' : '');

        const name = document.createElement('span');
        name.className = 'qs-editor-tab-name';
        name.textContent = filename;
        name.addEventListener('click', () => switchToFile(filename));

        const close = document.createElement('span');
        close.className = 'qs-editor-tab-close';
        const closeIcon = document.createElement('i');
        closeIcon.className = 'bi bi-x';
        close.appendChild(closeIcon);
        close.addEventListener('click', (e) => {
            e.stopPropagation();
            closeTab(filename);
        });

        tab.appendChild(name);
        tab.appendChild(close);
        container.appendChild(tab);
    });
}

// ── File display ─────────────────────────────────────────────

function updateCurrentFileDisplay(filename) {
    if (filename) {
        switchTab('file');
    } else {
        switchTab('results');
    }
}

// ── File CRUD ────────────────────────────────────────────────

// First free name: query.sql, query2.sql, query3.sql... (compared case-insensitively)
function nextAvailableFilename(store, base = 'query') {
    const taken = new Set(Object.keys(store.files).map(name => name.toLowerCase()));
    let candidate = `${base}.sql`;
    for (let i = 2; taken.has(candidate.toLowerCase()); i++) {
        candidate = `${base}${i}.sql`;
    }
    return candidate;
}

function createFile() {
    const input = document.getElementById('newFileName');
    input.value = nextAvailableFilename(loadFileStore());
    const modalEl = document.getElementById('createFileModal');
    // Pre-select the part before ".sql" so typing replaces it
    modalEl.addEventListener('shown.bs.modal', () => {
        input.focus();
        input.setSelectionRange(0, Math.max(0, input.value.length - 4));
    }, { once: true });
    bootstrap.Modal.getOrCreateInstance(modalEl).show();
}

function confirmCreateFile() {
    const filename = document.getElementById('newFileName').value.trim();
    if (!filename) {
        showError(message('filenameRequired'));
        return;
    }
    if (!isValidFilename(filename)) {
        showError(message('filenameInvalid'));
        return;
    }

    const store = loadFileStore();
    const duplicate = Object.keys(store.files).some(name => name.toLowerCase() === filename.toLowerCase());

    const modal = bootstrap.Modal.getInstance(document.getElementById('createFileModal'));
    modal.hide();

    if (duplicate) {
        showError(message('fileExists', { file: filename }));
        return;
    }

    store.order.push(filename);
    store.files[filename] = '';
    saveFileStore(store);

    renderFilesList(store.order);
    openFile(filename);
}

function deleteFile(filename) {
    fileToDeleteName = filename;
    document.getElementById('deletePrompt').textContent = message('deletePrompt', { file: filename });
    const modal = new bootstrap.Modal(document.getElementById('deleteConfirmModal'));
    modal.show();
}

function confirmDeleteFile() {
    const filename = fileToDeleteName;
    if (!filename) return;

    const modal = bootstrap.Modal.getInstance(document.getElementById('deleteConfirmModal'));
    modal.hide();

    const store = loadFileStore();
    store.order = store.order.filter(f => f !== filename);
    delete store.files[filename];
    saveFileStore(store);

    if (openTabs.includes(filename)) {
        closeTab(filename);
    }

    renderFilesList(store.order);
    fileToDeleteName = null;
}

function clearAllFiles() {
    const count = loadFileStore().order.length;
    if (count === 0) return;
    document.getElementById('clearAllPrompt').textContent = message('clearAllPrompt', { scripts: quantity(count, 'sqlScriptNoun') });
    bootstrap.Modal.getOrCreateInstance(document.getElementById('clearAllConfirmModal')).show();
}

function confirmClearAllFiles() {
    bootstrap.Modal.getInstance(document.getElementById('clearAllConfirmModal'))?.hide();

    // Empty the store first: closeTab() saves the content, but never resurrects a deleted file
    saveFileStore({ order: [], files: {} });
    [...openTabs].forEach(closeTab);

    renderFilesList([]);
}

// ── Import (.sql files / .zip/.7z archives, local or from a URL) ──
// The server extracts the scripts (zip/7z, download: /api/scriptimport); they are stored here, in localStorage.

function openImportModal() {
    document.getElementById('importFileInput').value = '';
    bootstrap.Modal.getOrCreateInstance(document.getElementById('importModal')).show();
}

async function confirmImport() {
    const source = document.querySelector('[data-role="import-source"]:checked').value;
    const rootOnly = document.getElementById('importRootOnly').checked;
    let request;

    if (source === 'url') {
        const url = document.getElementById('importUrlInput').value.trim();
        if (!/^https?:\/\/\S+$/i.test(url)) {
            showError(message('importUrlInvalid'));
            return;
        }
        request = { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ url, rootOnly }) };
    } else {
        const files = document.getElementById('importFileInput').files;
        if (!files || files.length === 0) {
            showError(message('importNoFile'));
            return;
        }
        const form = new FormData();
        for (const file of files) form.append('Files', file);
        form.append('RootOnly', rootOnly);
        request = { method: 'POST', body: form };
    }

    const button = document.getElementById('confirmImportButton');
    button.disabled = true;
    try {
        // The API has no language prefix: the page language goes in Accept-Language (errors are translated)
        request.headers = { ...(request.headers ?? {}), 'Accept-Language': document.documentElement.lang };
        const response = await fetch(`/api/scriptimport/${source === 'url' ? 'url' : 'files'}`, request);
        const payload = await response.json().catch(() => null);
        if (!response.ok) {
            showError(importErrorMessage(response.status, payload));
            return;
        }
        bootstrap.Modal.getInstance(document.getElementById('importModal'))?.hide();
        storeImportedScripts(payload.scripts, payload.skipped);
    } catch (error) {
        showError(message('importFailed', { reason: error.message }));
    } finally {
        button.disabled = false;
    }
}

function importErrorMessage(status, payload) {
    const validation = payload?.errors ? Object.values(payload.errors).flat().join(' ') : null;
    return payload?.detail || validation || payload?.title || message('importFailedHttp', { status });
}

function storeImportedScripts(scripts, skipped) {
    flushAutosave();
    const store = loadFileStore();
    for (const script of scripts) {
        if (store.files[script.name] === undefined) {
            store.order.push(script.name);
        }
        store.files[script.name] = script.content;
    }

    try {
        saveFileStore(store);
    } catch (error) {
        showError(message('storageFull', { reason: error.message }));
        return;
    }

    // A replaced script open in a tab shows its new content
    for (const script of scripts) {
        if (models[script.name] && models[script.name].getValue() !== script.content) {
            models[script.name].setValue(script.content);
        }
    }

    renderFilesList(store.order);
    if (scripts.length > 0) {
        openFile(scripts[0].name);
    }

    const imported = message('imported', { scripts: quantity(scripts.length, 'scriptNoun') });
    if (skipped.length > 0) {
        showInfo(`${imported} ${message('importSkipped', { files: skipped.join(', ') })}`);
    } else if (scripts.length > 1) {
        showSuccess(imported);
    }
}

function moveFileUp(filename) {
    const store = loadFileStore();
    const index = store.order.indexOf(filename);

    if (index > 0) {
        store.order.splice(index, 1);
        store.order.splice(index - 1, 0, filename);
        saveFileStore(store);
        renderFilesList(store.order);
    }
}

function moveFileDown(filename) {
    const store = loadFileStore();
    const index = store.order.indexOf(filename);

    if (index >= 0 && index < store.order.length - 1) {
        store.order.splice(index, 1);
        store.order.splice(index + 1, 0, filename);
        saveFileStore(store);
        renderFilesList(store.order);
    }
}

// ── Query execution ──────────────────────────────────────────

let lastResults = [];
let lastResultsByFile = {};
let activeResultFile = null;
let resultMode = 'grouped'; // 'grouped' | 'individual'
let activeResultSet = 0; // index of the SELECT result set shown in grouped mode
let runningFile = null; // file currently executing
let runningTargets = []; // { environment, server, database } targeted by the current execution

function getTargetsForEnvironments(group, environments) {
    const selected = new Set(environments);
    return Array.from(document.querySelectorAll('[data-role="exec-target"]'))
        .filter(row => row.dataset.group === group && selected.has(row.dataset.env))
        .map(row => ({ environment: row.dataset.env, server: row.dataset.server, database: row.dataset.db }));
}

// Targets of the running file that have not answered yet (shown as orange rows)
function getPendingTargets(source) {
    if (!isExecuting || source !== runningFile) return [];
    const received = new Set((lastResultsByFile[source] ?? []).map(r => `${r.server}\u0000${r.database}`));
    return runningTargets.filter(t => !received.has(`${t.server}\u0000${t.database}`));
}

// Group and environments picked in the execute modal
function getExecuteSelection() {
    const groupRadio = document.querySelector('[data-role="exec-group"]:checked');
    const group = groupRadio ? groupRadio.value : null;
    const environments = Array.from(document.querySelectorAll('[data-role="exec-env"]:checked'))
        .filter(cb => cb.dataset.group === group)
        .map(cb => cb.value);
    return { group, environments };
}

function toggleResultMode(mode) {
    resultMode = mode;
    document.querySelectorAll('[data-result-mode]').forEach(btn => {
        btn.classList.toggle('active', btn.dataset.resultMode === mode);
    });
    renderResults(lastResults);
}

function renderResultTabs() {
    const tabsEl = document.getElementById('result-file-tabs');
    if (!tabsEl) return;
    const files = Object.keys(lastResultsByFile);
    if (files.length === 0) { tabsEl.innerHTML = ''; return; }

    tabsEl.innerHTML = files.map(f => {
        const durations = lastResultsByFile[f].map(r => r.durationMs).filter(d => typeof d === 'number');
        const maxMs = durations.length > 0 ? Math.max(...durations) : undefined;
        return `<button class="qs-tab${activeResultFile === f ? ' active' : ''}" data-result-file="${escapeHtml(f)}" onclick="switchResultFile(this.dataset.resultFile)" title="${escapeHtml(message('slowestDatabase', { duration: formatDuration(maxMs) }))}">${escapeHtml(f)} <span class="qs-tab-duration">${formatDuration(maxMs)}</span></button>`;
    }).join('');
}

// "Errors only" checkbox of the results toolbar (_ResultsPanel.cshtml)
function isErrorsOnly() {
    return document.getElementById('errorsOnlyFilter')?.checked === true;
}

// Results of the active file tab, only the failed ones when "Errors only" is checked.
// Used by both display modes and by the exports (CSV, JSON, XLSX, COPY).
function getFilteredResults(results) {
    const errorsOnly = isErrorsOnly();
    return results.filter(r =>
        (!activeResultFile || r.source === activeResultFile) && (!errorsOnly || r.isError));
}

function getResultSetCount(results) {
    return results.reduce((max, r) => Math.max(max, r.tables.length), 0);
}

function renderResultSetTabs(results) {
    const tabsEl = document.getElementById('result-set-tabs');
    if (!tabsEl) return;
    const count = getResultSetCount(results);
    if (resultMode !== 'grouped' || count <= 1) { tabsEl.innerHTML = ''; return; }

    const buttons = [];
    for (let i = 0; i < count; i++) {
        const rowCount = results.reduce((sum, r) => sum + (r.tables[i]?.rows.length ?? 0), 0);
        buttons.push(`<button class="qs-tab${activeResultSet === i ? ' active' : ''}" data-result-set="${i}" onclick="switchResultSet(Number(this.dataset.resultSet))">${escapeHtml(message('resultSet', { number: i + 1 }))} <span class="qs-tab-duration">${quantity(rowCount, 'rowNoun')}</span></button>`);
    }
    tabsEl.innerHTML = buttons.join('');
}

function switchResultSet(index) {
    activeResultSet = index;
    renderResults(lastResults);
}

function switchResultFile(filename) {
    activeResultFile = filename;
    activeResultSet = 0;
    const tabsEl = document.getElementById('result-file-tabs');
    if (tabsEl) {
        tabsEl.querySelectorAll('[data-result-file]').forEach(t => {
            t.classList.toggle('active', t.dataset.resultFile === filename);
        });
    }
    renderResults(lastResults);
}

function renderResults(results) {
    const container = document.getElementById('results-container');
    if (!container) return;

    const running = getPendingTargets(activeResultFile);
    // A database still running has not failed: hidden while "Errors only" is checked
    const pending = isErrorsOnly() ? [] : running;

    if ((!results || results.length === 0) && running.length === 0) {
        renderResultSetTabs([]);
        container.innerHTML = `
            <div class="qs-empty-state">
                <span class="qs-empty-icon bi bi-caret-right-fill"></span>
                <span>${escapeHtml(message('awaitingExecution'))}</span>
            </div>`;
        return;
    }

    const filtered = getFilteredResults(results ?? []);
    const setCount = getResultSetCount(filtered);
    if (activeResultSet >= setCount) activeResultSet = Math.max(0, setCount - 1);
    renderResultSetTabs(filtered);

    if (isErrorsOnly() && filtered.length === 0) {
        container.innerHTML = `
            <div class="qs-empty-state">
                <span class="qs-empty-icon bi bi-check-circle"></span>
                <span>${escapeHtml(message('noErrors'))}</span>
            </div>`;
    } else if (resultMode === 'grouped') {
        renderGrouped(container, filtered, pending);
    } else {
        renderIndividual(container, filtered, pending);
    }
}

// Flattens one result set (the Nth SELECT of the script) across all targets.
// Targets without tables (errors, "rows affected" messages) appear in every result set.
function buildGroupedData(results, setIndex) {
    const allColumns = ['status', 'duration_ms', 'source', 'server', 'database'];
    let hasMessageOnly = false;
    const allRows = [];

    for (const result of results) {
        const hasMessage = result.message && result.tables.length === 0;
        const isAffected = hasMessage && !result.isError;

        if (hasMessage) {
            hasMessageOnly = true;
            allRows.push({
                __status: isAffected ? 'ok' : 'error',
                source: result.source ?? '',
                server: result.server,
                database: result.database,
                duration_ms: result.durationMs,
                __message: result.message
            });
            continue;
        }
        const table = result.tables[setIndex];
        if (!table) continue;
        for (const col of table.columns) {
            if (!allColumns.includes(col)) allColumns.push(col);
        }
        for (const row of table.rows) {
            allRows.push({
                __status: 'ok',
                source: result.source ?? '',
                server: result.server,
                database: result.database,
                duration_ms: result.durationMs,
                ...row
            });
        }
    }

    if (hasMessageOnly && !allColumns.includes('message')) {
        allColumns.push('message');
    }

    return { columns: allColumns, rows: allRows };
}

function renderGrouped(container, results, pending = []) {
    const { columns: allColumns, rows: dataRows } = buildGroupedData(results, activeResultSet);
    const pendingRows = pending.map(t => ({
        __status: 'running',
        source: activeResultFile ?? '',
        server: t.server,
        database: t.database
    }));
    const allRows = [...dataRows, ...pendingRows];

    if (allRows.length === 0) {
        container.innerHTML = `
            <div class="qs-empty-state">
                <span class="qs-empty-icon bi bi-caret-right-fill"></span>
                <span>${escapeHtml(message('noRows'))}</span>
            </div>`;
        return;
    }

    const thead = allColumns.map(c => `<th>${c === 'status' ? '' : (c === 'duration_ms' ? 'duration' : escapeHtml(c))}</th>`).join('');
    const tbody = allRows.map(row => {
        const cells = allColumns.map(c => {
            if (c === 'status') {
                const cls = row.__status === 'error' ? 'qs-dot-error'
                    : row.__status === 'running' ? 'qs-dot-running'
                    : 'qs-dot-ok';
                return `<td><span class="qs-dot ${cls}"></span></td>`;
            }
            if (c === 'source' || c === 'server' || c === 'database') {
                return `<td>${escapeHtml(String(row[c] ?? ''))}</td>`;
            }
            if (row.__status === 'running') {
                return c === 'duration_ms' ? `<td class="qs-cell-duration">${escapeHtml(message('running'))}</td>` : '<td></td>';
            }
            if (c === 'duration_ms') {
                return `<td class="qs-cell-duration">${formatDuration(row[c])}</td>`;
            }
            const val = row.__message && c === 'message'
                ? row.__message
                : (row[c] ?? null);
            return `<td>${val === null ? '<span class="qs-null">NULL</span>' : escapeHtml(String(val))}</td>`;
        }).join('');
        const rowClass = row.__status === 'running' ? ' class="qs-row-pending"'
            : row.__status === 'error' ? ' class="qs-row-error"'
            : '';
        return `<tr${rowClass}>${cells}</tr>`;
    }).join('');

    container.innerHTML = `
        <div class="qs-result-table-wrap">
            <table class="qs-result-table">
                <thead><tr>${thead}</tr></thead>
                <tbody>${tbody}</tbody>
            </table>
        </div>
        <div class="qs-result-summary">${escapeHtml(message('summary', { rows: quantity(dataRows.length, 'rowNoun'), targets: quantity(results.length, 'targetNoun') }))}${pending.length > 0 ? ` &middot; ${escapeHtml(message('summaryRunning', { running: pending.length }))}` : ''}</div>`;
}

function renderIndividual(container, results, pending = []) {
    const pendingHtml = pending.map(t => `
            <div class="qs-result-card">
                <div class="qs-result-header">
                    <span class="qs-result-dot qs-dot-running"></span>
                    <span class="qs-result-env">${escapeHtml(t.environment)}</span>
                    <span class="qs-result-sep">/</span>
                    <span class="qs-result-server">${escapeHtml(t.server)}</span>
                    <span class="qs-result-sep">/</span>
                    <span class="qs-result-db">${escapeHtml(t.database)}</span>
                    <div class="qs-spacer"></div>
                    <span class="qs-result-status" style="color:var(--warning)">${escapeHtml(message('statusRunning'))}</span>
                </div>
            </div>`).join('');

    container.innerHTML = pendingHtml + results.map(result => {
        const hasMessage = result.message && result.tables.length === 0;
        const isAffected = hasMessage && !result.isError;
        const failed = hasMessage && !isAffected;
        const statusLabel = message(failed ? 'statusFailed' : 'statusSuccess');
        const dotColor = failed ? 'var(--error)' : 'var(--success)';

        let tablesHtml = '';
        for (let i = 0; i < result.tables.length; i++) {
            const table = result.tables[i];
            if (table.rows.length === 0) continue;
            const thead = table.columns.map(c => `<th>${escapeHtml(c)}</th>`).join('');
            const tbody = table.rows.map(row => {
                const cells = table.columns.map(c => {
                    const val = row[c] ?? null;
                    return `<td>${val === null ? '<span class="qs-null">NULL</span>' : escapeHtml(String(val))}</td>`;
                }).join('');
                return `<tr>${cells}</tr>`;
            }).join('');
            tablesHtml += `
                <div class="qs-result-table-label">${escapeHtml(message('table', { number: i + 1 }))} &middot; ${escapeHtml(quantity(table.rows.length, 'rowNoun'))}</div>
                <div class="qs-result-table-wrap">
                    <table class="qs-result-table">
                        <thead><tr>${thead}</tr></thead>
                        <tbody>${tbody}</tbody>
                    </table>
                </div>`;
        }

        const msgHtml = result.message
            ? `<div class="qs-result-message">${escapeHtml(result.message)}</div>`
            : '';

        return `
            <div class="qs-result-card">
                <div class="qs-result-header">
                    <span class="qs-result-dot" style="background:${dotColor}"></span>
                    <span class="qs-result-env">${escapeHtml(result.environment)}</span>
                    <span class="qs-result-sep">/</span>
                    <span class="qs-result-server">${escapeHtml(result.server)}</span>
                    <span class="qs-result-sep">/</span>
                    <span class="qs-result-db">${escapeHtml(result.database)}</span>
                    <div class="qs-spacer"></div>
                    <span class="qs-result-duration" title="${escapeHtml(message('executionTime'))}">${formatDuration(result.durationMs)}</span>
                    <span class="qs-result-status" style="color:${dotColor}">${escapeHtml(statusLabel)}</span>
                </div>
                ${msgHtml}
                ${tablesHtml}
            </div>`;
    }).join('');
}

function formatDuration(ms) {
    if (typeof ms !== 'number') return '—';
    return ms < 1000 ? `${ms} ms` : `${(ms / 1000).toFixed(2)} s`;
}

function escapeHtml(str) {
    const div = document.createElement('div');
    div.textContent = str;
    return div.innerHTML;
}

function getGroupedData() {
    if (!lastResults || lastResults.length === 0) return null;
    return buildGroupedData(getFilteredResults(lastResults), activeResultSet);
}

function downloadBlob(blob, filename) {
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    a.click();
    URL.revokeObjectURL(url);
}

function exportCSV() {
    const data = getGroupedData();
    if (!data || data.rows.length === 0) return;
    const lines = [data.columns.join(',')];
    for (const row of data.rows) {
        lines.push(data.columns.map(c => {
            const v = c === 'status' ? (row.__status === 'error' ? 'error' : 'ok') : (row[c] ?? '');
            const s = String(v);
            return s.includes(',') || s.includes('"') || s.includes('\n') ? '"' + s.replace(/"/g, '""') + '"' : s;
        }).join(','));
    }
    downloadBlob(new Blob([lines.join('\n')], { type: 'text/csv;charset=utf-8;' }), 'sql-thunderstorm-results.csv');
}

function exportJSON() {
    const data = getGroupedData();
    if (!data || data.rows.length === 0) return;
    const clean = data.rows.map(row => {
        const obj = {};
        for (const c of data.columns) {
            if (c === 'status') {
                obj[c] = row.__status;
            } else if (c === 'source' || c === 'server' || c === 'database' || c === 'duration_ms') {
                obj[c] = row[c] ?? null;
            } else if (row.__message && c === 'message') {
                obj[c] = row.__message;
            } else {
                obj[c] = row[c] ?? null;
            }
        }
        return obj;
    });
    downloadBlob(new Blob([JSON.stringify(clean, null, 2)], { type: 'application/json' }), 'sql-thunderstorm-results.json');
}

function exportXLSX() {
    const data = getGroupedData();
    if (!data || data.rows.length === 0) return;
    const wsData = [data.columns.map(c => c === 'status' ? 'status' : c)];
    for (const row of data.rows) {
        wsData.push(data.columns.map(c => {
            if (c === 'status') return row.__status === 'error' ? 'error' : 'ok';
            if (row.__message && c === 'message') return row.__message;
            return row[c] ?? null;
        }));
    }
    const ws = XLSX.utils.aoa_to_sheet(wsData);
    const wb = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(wb, ws, 'Results');
    XLSX.writeFile(wb, 'sql-thunderstorm-results.xlsx');
}

function getExportCellValue(row, column) {
    let value;
    if (column === 'status') {
        value = row.__status === 'error' ? 'error' : 'ok';
    } else if (row.__message && column === 'message') {
        value = row.__message;
    } else {
        value = row[column] ?? '';
    }
    return String(value);
}

async function copyResults() {
    const data = getGroupedData();
    if (!data || data.rows.length === 0) return;

    const cleanTsv = s => s.replace(/[\t\r\n]+/g, ' ');
    const tsvLines = [data.columns.map(cleanTsv).join('\t')];
    for (const row of data.rows) {
        tsvLines.push(data.columns.map(c => cleanTsv(getExportCellValue(row, c))).join('\t'));
    }
    const tsv = tsvLines.join('\r\n');

    // Clipboard payload only (not displayed): lets Outlook/Word/Teams paste a real table
    const headerCells = data.columns.map(c => `<th>${escapeHtml(c)}</th>`).join('');
    const bodyRows = data.rows
        .map(row => `<tr>${data.columns.map(c => `<td>${escapeHtml(getExportCellValue(row, c))}</td>`).join('')}</tr>`)
        .join('');
    const html = `<table border="1" style="border-collapse:collapse"><thead><tr>${headerCells}</tr></thead><tbody>${bodyRows}</tbody></table>`;

    try {
        if (window.ClipboardItem && navigator.clipboard.write) {
            await navigator.clipboard.write([new ClipboardItem({
                'text/plain': new Blob([tsv], { type: 'text/plain' }),
                'text/html': new Blob([html], { type: 'text/html' })
            })]);
        } else {
            await navigator.clipboard.writeText(tsv);
        }
        const button = document.getElementById('copyResultsButton');
        const original = button.innerHTML;
        button.textContent = message('copied', { rows: data.rows.length });
        setTimeout(() => { button.innerHTML = original; }, 1500);
    } catch (err) {
        showError(message('clipboardFailed', { reason: err.message }));
    }
}

let signalrConnection = null;
let isExecuting = false;
let stopRequested = false;

async function getSignalRConnection() {
    if (signalrConnection && signalrConnection.state === signalR.HubConnectionState.Connected) {
        return signalrConnection;
    }
    signalrConnection = new signalR.HubConnectionBuilder()
        // The hub has no language prefix: ?culture= carries the page language (its error messages are translated)
        .withUrl(`/hubs/query?culture=${encodeURIComponent(document.documentElement.lang)}`)
        .withAutomaticReconnect()
        .build();
    await signalrConnection.start();
    return signalrConnection;
}

function onExecuteButtonClick() {
    if (isExecuting) {
        stopRequested = true;
        stopExecution();
    } else {
        openExecuteModal();
    }
}

let pendingQueries = null; // files validated before the execute modal opens

function openExecuteModal() {
    switchTab('results');
    const queries = collectQueriesToExecute();
    if (!queries) return;
    pendingQueries = queries;
    bootstrap.Modal.getOrCreateInstance(document.getElementById('executeModal')).show();
}

function confirmExecute() {
    const { group, environments } = getExecuteSelection();
    if (!group || environments.length === 0 || !pendingQueries) return;
    const queries = pendingQueries;
    pendingQueries = null;
    bootstrap.Modal.getOrCreateInstance(document.getElementById('executeModal')).hide();
    executeQuery(group, environments, queries);
}

// Flushes pending edits, then returns the selected non-empty files, or null (after telling the user why)
function collectQueriesToExecute() {
    flushAutosave();

    const store = loadFileStore();
    const selectedSet = new Set(
        Array.from(document.querySelectorAll('[data-role="file-select"]:checked'))
            .map(cb => cb.closest('.qs-file-item').querySelector('[data-role="file-link"]').dataset.filename)
    );

    if (selectedSet.size === 0) {
        showInfo(message('selectFile'));
        return null;
    }

    const queries = store.order
        .filter(name => selectedSet.has(name))
        .map(name => ({ name, query: store.files[name] ?? '' }))
        .filter(f => f.query.trim() !== '');

    if (queries.length === 0) {
        showInfo(message('filesEmpty'));
        return null;
    }

    return queries;
}

function setExecutingState(executing) {
    isExecuting = executing;

    const btn = document.getElementById('execute-btn');
    const label = document.getElementById('execute-label');
    if (btn) btn.classList.toggle('is-stopping', executing);
    if (label) label.textContent = message(executing ? 'stop' : 'execute');

}

async function stopExecution() {
    if (signalrConnection && signalrConnection.state === signalR.HubConnectionState.Connected) {
        try {
            await signalrConnection.invoke('StopExecution');
        } catch (error) {
            console.error('Error stopping execution:', error);
        }
    }
}

async function executeQuery(group, selectedEnvironments, queries) {
    stopRequested = false;
    switchTab('results');

    setExecutingState(true);

    const container = document.getElementById('results-container');
    if (container) {
        container.innerHTML = `
            <div class="qs-empty-state">
                <span class="qs-icon-spin bi bi-arrow-repeat" style="font-size:20px;color:var(--accent)"></span>
                <span>${escapeHtml(message('executing', { files: quantity(queries.length, 'fileNoun') }))}</span>
            </div>`;
    }

    try {
        lastResults = [];
        lastResultsByFile = {};
        activeResultFile = null;
        activeResultSet = 0;
        runningTargets = getTargetsForEnvironments(group, selectedEnvironments);

        const connection = await getSignalRConnection();

        const resultHandler = (result) => {
            lastResults.push(result);

            if (!lastResultsByFile[result.source]) {
                lastResultsByFile[result.source] = [];
            }
            lastResultsByFile[result.source].push(result);

            if (!activeResultFile) {
                activeResultFile = result.source;
            }

            renderResultTabs();
            renderResults(lastResults);
        };

        const errorHandler = (message) => {
            showError(message);
        };

        connection.on('ResultReceived', resultHandler);
        connection.on('ExecutionError', errorHandler);

        await connection.invoke('BeginExecution');

        for (const q of queries) {
            if (stopRequested || !isExecuting) break;
            runningFile = q.name;
            if (!lastResultsByFile[q.name]) lastResultsByFile[q.name] = [];
            if (!activeResultFile) activeResultFile = q.name;
            renderResultTabs();
            renderResults(lastResults);
            await connection.invoke('ExecuteQuery', group, selectedEnvironments, q.query, q.name);
        }

        connection.off('ResultReceived', resultHandler);
        connection.off('ExecutionError', errorHandler);

    } catch (error) {
        console.error('Error executing query:', error);
        showError(message('executeFailed', { reason: error.message }));
    } finally {
        setExecutingState(false);
        runningFile = null;
        renderResultTabs();
        renderResults(lastResults);
    }
}

// ── Settings: Browse databases ───────────────────────────────
// The modal and its list are rendered by the server after a Browse post (inside the environment form, so
// "Add selected" posts the ticked checkboxes); JS only opens it and filters the lines.

function initBrowseDatabases() {
    const modalEl = document.getElementById('browseDatabasesModal');
    if (!modalEl) return;

    const filter = document.getElementById('browseDatabasesFilter');
    if (filter) {
        const noMatch = document.getElementById('browseDatabasesNoMatch');
        filter.addEventListener('input', () => {
            const term = filter.value.trim().toLowerCase();
            let visible = 0;
            modalEl.querySelectorAll('[data-role="browse-item"]').forEach(item => {
                const match = item.dataset.name.includes(term);
                item.hidden = !match;
                if (match) visible++;
            });
            noMatch.hidden = visible > 0;
        });
        // Enter would submit the environment form as a Save
        filter.addEventListener('keydown', event => {
            if (event.key === 'Enter') event.preventDefault();
        });
        modalEl.addEventListener('shown.bs.modal', () => filter.focus());
    }

    bootstrap.Modal.getOrCreateInstance(modalEl).show();
}

// ── Passkeys ─────────────────────────────────────────────────
// Forms marked data-role="passkey-form" (login: data-passkey="get", Settings > Users: "create"). On submit the options
// made by ASP.NET Core Identity are fetched (data-options-url, with the antiforgery token of the form), the browser
// creates or uses a passkey, its JSON goes in the hidden data-role="passkey-credential" field, then the form is posted:
// the server verifies it and answers with a page, like any form.

function passkeysSupported() {
    return window.isSecureContext
        && typeof window.PublicKeyCredential?.parseCreationOptionsFromJSON === 'function'
        && typeof window.PublicKeyCredential?.parseRequestOptionsFromJSON === 'function';
}

function initPasskeyForms() {
    document.querySelectorAll('[data-role="passkey-form"]').forEach(form => {
        form.addEventListener('submit', async event => {
            event.preventDefault();
            if (!passkeysSupported()) {
                showError(message('unsupported'));
                return;
            }

            const submit = form.querySelector('[type="submit"]');
            submit.disabled = true;
            try {
                const response = await fetch(form.dataset.optionsUrl, {
                    method: 'POST',
                    credentials: 'same-origin',
                    headers: { 'RequestVerificationToken': form.querySelector('input[name="__RequestVerificationToken"]').value }
                });
                if (!response.ok) throw new Error(`HTTP ${response.status}`);
                const options = await response.json();
                const credential = form.dataset.passkey === 'create'
                    ? await navigator.credentials.create({ publicKey: PublicKeyCredential.parseCreationOptionsFromJSON(options) })
                    : await navigator.credentials.get({ publicKey: PublicKeyCredential.parseRequestOptionsFromJSON(options) });
                form.querySelector('[data-role="passkey-credential"]').value = JSON.stringify(credential);
                // HTMLFormElement.submit() posts without firing this handler again
                form.submit();
            } catch (error) {
                submit.disabled = false;
                if (error?.name === 'NotAllowedError' || error?.name === 'AbortError') {
                    showError(message('cancelled'));
                } else {
                    showError(message('failed', { error: error?.message ?? String(error) }));
                }
            }
        });
    });
}

// ── History page ─────────────────────────────────────────────
// The execution header is a server-rendered partial (/History/Execution?id=) loaded by AJAX;
// its results are embedded as JSON and rendered by the same engine as Home (modes, tabs, exports).

function initHistory() {
    const list = document.querySelector('[data-role="history-list"]');
    if (!list) return;

    list.addEventListener('click', event => {
        const link = event.target.closest('[data-history-id]');
        if (!link || event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) return;
        event.preventDefault();
        loadHistoryExecution(link.dataset.historyId, link.href, true);
    });

    window.addEventListener('popstate', () => {
        const url = new URL(window.location.href);
        const id = url.pathname.match(/\/History\/Index\/([^/]+)/i)?.[1] ?? url.searchParams.get('id');
        // No id in the URL: the server picks the execution to show (newest matching the filter)
        if (id) loadHistoryExecution(id, window.location.href, false);
        else window.location.reload();
    });

    // Restore buttons live in the AJAX-loaded partial (some inside a <summary>: don't toggle it)
    document.addEventListener('click', event => {
        const button = event.target.closest('[data-role="history-restore"]');
        if (!button) return;
        event.preventDefault();
        event.stopPropagation();
        requestHistoryRestore(button.dataset.source ?? null);
    });
    document.getElementById('confirmRestoreButton')?.addEventListener('click', () => {
        bootstrap.Modal.getOrCreateInstance(document.getElementById('restoreConfirmModal')).hide();
        applyHistoryRestore();
    });

    // Purge modal: "Everything" disables the days field, so the browser neither validates nor sends it
    const purgeDays = document.querySelector('[data-role="purge-days"]');
    const purgeDaysUnit = document.querySelector('[data-role="purge-days-unit"]');
    purgeDays?.addEventListener('input', () => {
        // The noun alone: quantity() gives "<count> <noun>"
        purgeDaysUnit.textContent = quantity(Number(purgeDays.value), 'dayNoun').replace(/^\S+\s/, '');
    });
    document.querySelectorAll('[data-role="purge-scope"]').forEach(radio => {
        radio.addEventListener('change', () => {
            purgeDays.disabled = document.querySelector('[data-role="purge-scope"]:checked').value === 'true';
        });
    });

    showHistoryResults();
}

// ── Restore an execution into the editor ─────────────────────
// Replaces every script of the editor with the scripts of the execution (all, or only `source`),
// then opens Home with them in tabs and the execute modal preset to the same group/environments.

const RESTORE_SESSION_KEY = 'sqlthunderstorm.restore';
let pendingRestore = null;  // History page: what the confirm button will restore
let restoredSession = null; // Home page: { open, group, environments } left by a restore

function toScriptFilename(source, taken) {
    let base = String(source).replace(/[^a-zA-Z0-9_.-]+/g, '_').replace(/\.sql$/i, '') || 'query';
    let name = `${base}.sql`;
    for (let i = 2; taken.has(name.toLowerCase()); i++) name = `${base}${i}.sql`;
    taken.add(name.toLowerCase());
    return name;
}

function requestHistoryRestore(source) {
    const data = getHistoryData();
    if (!data) return;

    const scripts = source === null ? data.scripts : data.scripts.filter(s => s.source === source);
    const taken = new Set();
    pendingRestore = {
        group: data.group,
        environments: data.environments,
        files: scripts.map(s => ({ name: toScriptFilename(s.source, taken), query: s.query }))
    };

    const current = loadFileStore().order.length;
    if (current === 0) {
        applyHistoryRestore();
        return;
    }
    document.getElementById('restorePrompt').textContent = message('restorePrompt', {
        current: quantity(current, 'scriptNoun'),
        next: quantity(pendingRestore.files.length, 'scriptNoun')
    });
    bootstrap.Modal.getOrCreateInstance(document.getElementById('restoreConfirmModal')).show();
}

function applyHistoryRestore() {
    if (!pendingRestore) return;
    const store = { order: [], files: {} };
    for (const file of pendingRestore.files) {
        store.order.push(file.name);
        store.files[file.name] = file.query;
    }
    saveFileStore(store);
    sessionStorage.setItem(RESTORE_SESSION_KEY, JSON.stringify({
        open: store.order,
        group: pendingRestore.group,
        environments: pendingRestore.environments
    }));
    pendingRestore = null;
    window.location.href = clientUrl('homeUrl');
}

// Home: read (once) what a restore left in sessionStorage
function takeRestoredSession() {
    if (!document.getElementById('executeModal')) return null;
    let session = null;
    try {
        session = JSON.parse(sessionStorage.getItem(RESTORE_SESSION_KEY) ?? 'null');
        sessionStorage.removeItem(RESTORE_SESSION_KEY);
    } catch (error) {
        console.error('Invalid restore data:', error);
    }
    return session;
}

// Home: preset the execute modal to the group and environments of the restored execution
function applyRestoredSelection() {
    if (!restoredSession) return;
    const radio = Array.from(document.querySelectorAll('[data-role="exec-group"]'))
        .find(r => r.value === restoredSession.group);
    if (!radio) return; // group removed from the configuration since: keep the defaults

    radio.checked = true;
    const environments = new Set(restoredSession.environments);
    document.querySelectorAll('[data-role="exec-env"]').forEach(cb => {
        cb.checked = cb.dataset.group === restoredSession.group && environments.has(cb.value);
    });
}

async function loadHistoryExecution(id, url, push) {
    const detail = document.getElementById('history-detail');
    if (!detail) { window.location.href = url; return; }

    detail.classList.add('is-loading');
    try {
        const response = await fetch(`${clientUrl('executionUrl')}?id=${encodeURIComponent(id)}`);
        if (!response.ok) {
            showError(response.status === 404 ? message('executionGone') : message('executionLoadFailedHttp', { status: response.status }));
            return;
        }
        detail.innerHTML = await response.text();
        detail.scrollTop = 0;
        if (push) history.pushState(null, '', url);
        document.querySelectorAll('[data-history-id]').forEach(a => {
            a.classList.toggle('active', a.dataset.historyId === id);
        });
        showHistoryResults();
    } catch (error) {
        showError(message('executionLoadFailed', { reason: error.message }));
    } finally {
        detail.classList.remove('is-loading');
    }
}

function getHistoryData() {
    const data = document.querySelector('[data-role="history-results"]');
    return data ? JSON.parse(data.textContent) : null;
}

function showHistoryResults() {
    const data = getHistoryData();
    if (!data) return;

    const scripts = data.scripts;
    lastResults = [];
    lastResultsByFile = {};
    for (const script of scripts) {
        const results = script.results.map(r => ({ ...r, source: script.source }));
        lastResultsByFile[script.source] = results;
        lastResults.push(...results);
    }
    activeResultFile = scripts.length > 0 ? scripts[0].source : null;
    activeResultSet = 0;
    renderResultTabs();
    renderResults(lastResults);
}

// Monaco Editor callback
function onMonacoEditorReady(editor) {
    monacoEditor = editor;
    const store = loadFileStore();
    const restored = (restoredSession?.open ?? []).filter(name => store.files[name] !== undefined);
    if (restored.length > 0) {
        restored.forEach(name => openFile(name));
        openFile(restored[0]);
    } else if (store.order.length > 0 && !activeTab) {
        openFile(store.order[0]);
    }
}
