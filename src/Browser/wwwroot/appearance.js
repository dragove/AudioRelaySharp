// Keep preferences per origin. The current page still works without storage.
let current = {};
try {
    const saved = JSON.parse(localStorage.getItem('ars.appearance'));
    if (saved && typeof saved === 'object') current = saved;
} catch { /* Missing or inaccessible site storage. */ }

export function theme() { return typeof current.key === 'string' ? current.key : ''; }
export function dark() { return current.dark !== false; }
export function reduced() { return current.reduced === true; }

export function tint(color) {
    document.querySelector('meta[name="theme-color"]')?.setAttribute('content', color);
    document.body.style.backgroundColor = color;
}

export function save(key, dark, reduced) {
    current = {key, dark, reduced};
    try { localStorage.setItem('ars.appearance', JSON.stringify(current)); } catch { /* Session only. */ }
}
