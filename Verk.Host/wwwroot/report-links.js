// The frame has an opaque origin. Trust only the focused widget and destinations
// already published as links in its own report, never a URL supplied by a message.
window.addEventListener("message", event => {
    if (event.origin !== "null" || event.data?.type !== "verk.openReportLink" || !navigator.userActivation?.isActive) return;

    const frame = document.activeElement;
    if (!frame?.matches("iframe.dashboard-widget[srcdoc][data-report-links]") ||
        frame.contentWindow !== event.source || frame.closest("[inert]")) return;

    for (const link of JSON.parse(frame.dataset.reportLinks)) {
        const url = URL.parse(link);
        if (!url || url.href !== event.data.href || !["http:", "https:"].includes(url.protocol)) continue;
        if (url.username || url.password) return;
        window.open(url.href, "_blank", "noopener,noreferrer");
        return;
    }
});
