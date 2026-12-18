// Thin Chart.js wrapper called from the Chart.razor component.
// Colors: fixed categorical order (never cycled), ordinal blue ramp for ordered buckets (aging).
(function () {
    const categorical = ['#257de0', '#f47230', '#00b894', '#f2a600', '#ee7fac', '#008a17', '#6a4ce2', '#ec4647'];
    const ordinal = ['#84b9f3', '#519ced', '#257de0', '#1b64be', '#0f4a96'];
    const text = '#666666', grid = '#ececec';
    const charts = {};

    const money = new Intl.NumberFormat(undefined, { notation: 'compact', maximumFractionDigits: 1 });
    const moneyFull = new Intl.NumberFormat(undefined, { maximumFractionDigits: 0 });
    const num = new Intl.NumberFormat(undefined, { maximumFractionDigits: 0 });

    function build(cfg) {
        const palette = cfg.palette === 'ordinal' ? ordinal : categorical;
        const horizontal = !!cfg.horizontal;
        const valueAxis = horizontal ? 'x' : 'y';
        const categoryAxis = horizontal ? 'y' : 'x';
        const isLine = cfg.type === 'line';

        const datasets = cfg.series.map((s, i) => {
            const color = palette[(s.slot ?? i) % palette.length];
            return {
                label: s.label,
                data: s.values,
                counts: s.counts, // shown in tooltips
                backgroundColor: color,
                borderColor: isLine ? color : '#ffffff',
                borderWidth: isLine ? 2 : (cfg.stacked ? { [horizontal ? 'right' : 'top']: 2 } : 0),
                borderRadius: isLine ? 0 : 4,
                borderSkipped: 'start',
                pointRadius: isLine ? 3 : 0,
                pointHoverRadius: 6,
                tension: 0.25,
                maxBarThickness: 28,
            };
        });

        const fmtValue = v => cfg.money ? money.format(v) : num.format(v);
        return {
            type: cfg.type,
            data: { labels: cfg.labels, datasets },
            options: {
                indexAxis: horizontal ? 'y' : 'x',
                responsive: true,
                maintainAspectRatio: false,
                animation: { duration: 250 },
                interaction: { mode: 'index', intersect: false },
                plugins: {
                    legend: { display: datasets.length > 1, position: 'top', align: 'end', labels: { color: text, boxWidth: 10, boxHeight: 10, usePointStyle: true } },
                    tooltip: {
                        callbacks: {
                            label: ctx => {
                                const v = ctx.parsed[valueAxis];
                                const shown = cfg.money ? moneyFull.format(v) : num.format(v);
                                const count = ctx.dataset.counts ? ` · ${num.format(ctx.dataset.counts[ctx.dataIndex])} records` : '';
                                return ` ${ctx.dataset.label}: ${shown}${count}`;
                            },
                        },
                    },
                },
                scales: {
                    [valueAxis]: {
                        stacked: !!cfg.stacked, beginAtZero: true,
                        grid: { color: grid }, border: { display: false },
                        ticks: { color: text, callback: fmtValue, maxTicksLimit: 6 },
                    },
                    [categoryAxis]: {
                        stacked: !!cfg.stacked,
                        grid: { display: false },
                        ticks: { color: text, autoSkip: true, maxRotation: 0,
                                 callback: function (val) { const l = this.getLabelForValue(val); return l && l.length > 28 ? l.slice(0, 27) + '…' : l; } },
                    },
                },
            },
        };
    }

    window.nsCharts = {
        render(id, cfg) {
            const el = document.getElementById(id);
            if (!el || !window.Chart) return;
            if (charts[id]) charts[id].destroy();
            charts[id] = new Chart(el, build(cfg));
        },
        destroy(id) {
            if (charts[id]) { charts[id].destroy(); delete charts[id]; }
        },
    };
})();
