import { dotnet } from './_framework/dotnet.js';

const loadingEl = document.getElementById('maui-loading');

try {
    const { runMain } = await dotnet.create();
    await runMain();
    loadingEl?.remove();
} catch (err) {
    console.error(err);
    if (loadingEl) {
        loadingEl.style.color = '#ef4444';
        loadingEl.style.padding = '16px';
        loadingEl.style.wordBreak = 'break-all';
        loadingEl.textContent = `加载失败: ${err?.message ?? err}`;
    }
}
