try {
    const {createAwAuiRuntime} = await import('./_content/AwAUI.Browser/awaui-boot.js');
    const runtime = await createAwAuiRuntime();
    await runtime.runMain(runtime.getConfig().mainAssemblyName, []);
    document.querySelector('#load').remove();
} catch (error) {
    console.error(error);
    document.querySelector('small').textContent = '播放器加载失败，请检查网络并刷新页面。';
}
