
(function (root) {
    'use strict';

    const NORMAL = '#267345';
    const ABNORMAL = '#b42332';
    const NEUTRAL = '#4b5563';
    const REFERENCE = '#528568';
    const REFERENCE_FILL = 'rgba(38, 115, 69, 0.07)';

    const finite = Number.isFinite;

    function build(data) {
        const values = data.datasets[0].data;
        const lower = data.lowerLimits;
        const upper = data.upperLimits;

        const single = values.length === 1;

        const classifications = values.map((value, i) => {
            const lo = lower[i];
            const hi = upper[i];

            if (!finite(value) ||
                !finite(lo) ||
                !finite(hi) ||
                lo > hi) {
                return 'Numeric range unavailable';
            }

            if (value < lo) {
                return 'Below recorded range';
            }

            if (value > hi) {
                return 'Above recorded range';
            }

            return 'Within recorded range';
        });

        const colours = classifications.map(status => {
            if (status === 'Within recorded range') {
                return NORMAL;
            }

            if (status === 'Above recorded range' ||
                status === 'Below recorded range') {
                return ABNORMAL;
            }

            return NEUTRAL;
        });

        const visible = values
            .concat(lower, upper)
            .filter(finite);

        const minimum = visible.length
            ? Math.min(...visible)
            : 0;

        const maximum = visible.length
            ? Math.max(...visible)
            : 1;

        const padding = Math.max(
            (maximum - minimum) * 0.2,
            Math.max(Math.abs(minimum), Math.abs(maximum)) * 0.04,
            0.1
        );

        const usable = finite(lower[0]) &&
            finite(upper[0]) &&
            lower[0] <= upper[0];

        function referencePoints(source) {
            if (!single) {
                return source;
            }

            if (!usable) {
                return [];
            }

            return [
                { x: 0, y: source[0] },
                { x: 1, y: source[0] }
            ];
        }

        // Colour patient results according to their
        // recorded reference range.
        function linePaint(chart, first, last) {
            const lo = lower[first];
            const hi = upper[first];

            if (!finite(lo) ||
                !finite(hi) ||
                lo > hi ||
                !finite(lower[last]) ||
                !finite(upper[last]) ||
                lower[last] > upper[last]) {
                return NEUTRAL;
            }

            if (lo !== lower[last] || hi !== upper[last]) {
                return colours[first] === ABNORMAL ||
                    colours[last] === ABNORMAL
                    ? ABNORMAL
                    : NORMAL;
            }

            const yScale = chart.scales.y;
            const area = chart.chartArea;

            if (!yScale || !area ||
                area.bottom <= area.top) {
                return colours[last];
            }

            const top = area.top;
            const bottom = area.bottom;
            const height = bottom - top;

            const clamp = value =>
                Math.max(0, Math.min(1, value));

            const upperStop = clamp(
                (yScale.getPixelForValue(hi) - top) / height
            );

            const lowerStop = clamp(
                (yScale.getPixelForValue(lo) - top) / height
            );

            const gradient = chart.ctx.createLinearGradient(
                0, top, 0, bottom
            );

            gradient.addColorStop(0, ABNORMAL);
            gradient.addColorStop(upperStop, ABNORMAL);
            gradient.addColorStop(upperStop, NORMAL);
            gradient.addColorStop(lowerStop, NORMAL);
            gradient.addColorStop(lowerStop, ABNORMAL);
            gradient.addColorStop(1, ABNORMAL);

            return gradient;
        }

        // ============================================
        // DATASETS
        // ============================================

        const datasets = [
            {
                label: 'Minimum reference limit',
                data: referencePoints(lower),
                borderColor: REFERENCE,
                borderWidth: 1.8,
                borderDash: [6, 4],
                pointRadius: 0,
                pointHoverRadius: 0,
                fill: false,
                tension: 0,
                spanGaps: false,
                showLine: true,
                order: 2
            },
            {
                label: 'Maximum reference limit',
                data: referencePoints(upper),
                borderColor: REFERENCE,
                borderWidth: 1.8,
                borderDash: [6, 4],
                pointRadius: 0,
                pointHoverRadius: 0,
                fill: false,
                tension: 0,
                spanGaps: false,
                showLine: true,
                order: 2
            },
            {
                label: 'Your measured result',
                data: single
                    ? [{ x: 1, y: values[0] }]
                    : values,

                borderColor: NORMAL,

                segment: {
                    borderColor: context => linePaint(
                        context.chart,
                        context.p0DataIndex,
                        context.p1DataIndex
                    )
                },

                borderWidth: 3,
                pointRadius: 5,
                pointHoverRadius: 8,
                pointHitRadius: 16,
                pointBackgroundColor: colours,
                pointBorderColor: '#ffffff',
                pointBorderWidth: 2,
                pointStyle: 'circle',
                cubicInterpolationMode: 'monotone',
                tension: 0.35,
                spanGaps: false,
                showLine: values.length > 2,
                fill: false,
                order: 0
            }
        ];

        // ============================================
        // REFERENCE RANGE ANNOTATIONS
        // ============================================

        const annotations = {};

        const common = data.referenceRange &&
            finite(data.referenceRange.lower) &&
            finite(data.referenceRange.upper) &&
            data.referenceRange.lower <= data.referenceRange.upper;

        const lo = single
            ? lower[0]
            : common
                ? data.referenceRange.lower
                : null;

        const hi = single
            ? upper[0]
            : common
                ? data.referenceRange.upper
                : null;

        if (finite(lo) &&
            finite(hi) &&
            lo <= hi) {

            // Shaded region showing the recorded range.
            annotations.referenceBand = {
                type: 'box',
                yMin: lo,
                yMax: hi,
                backgroundColor: REFERENCE_FILL,
                borderWidth: 0,
                drawTime: 'beforeDatasetsDraw'
            };

            // Minimum: label towards the left and
            // below its reference line.
            annotations.minimumLine = {
                type: 'line',
                yMin: lo,
                yMax: lo,
                borderColor: REFERENCE,
                borderWidth: 2,
                borderDash: [6, 4],
                drawTime: 'beforeDatasetsDraw',

                label: {
                    display: true,
                    content: 'Minimum ' + lo,
                    position: 'start',
                    xAdjust: 8,
                    yAdjust: 18,
                    backgroundColor: '#eaf5ec',
                    color: '#166534',
                    font: {
                        size: 11,
                        weight: '600'
                    },
                    padding: 5
                }
            };

            // Maximum: label towards the right and
            // above its reference line.
            annotations.maximumLine = {
                type: 'line',
                yMin: hi,
                yMax: hi,
                borderColor: REFERENCE,
                borderWidth: 2,
                borderDash: [6, 4],
                drawTime: 'beforeDatasetsDraw',

                label: {
                    display: true,
                    content: 'Maximum ' + hi,
                    position: 'end',
                    xAdjust: -8,
                    yAdjust: -18,
                    backgroundColor: '#eaf5ec',
                    color: '#166534',
                    font: {
                        size: 11,
                        weight: '600'
                    },
                    padding: 5
                }
            };
        }

        // ============================================
        // CUSTOM CURVE FOR ONE OR TWO RESULTS
        // ============================================

        const curvePlugin = {
            id: 'hemaResultCurve',

            beforeDatasetsDraw(chart) {
                const ctx = chart.ctx;
                const meta = chart.getDatasetMeta(2);
                const points = meta.data;

                let start;
                let end;

                if (single && usable && points[0]) {
                    start = {
                        x: chart.scales.x.getPixelForValue(0),
                        y: chart.scales.y.getPixelForValue(lower[0])
                    };

                    end = points[0];
                }
                else if (
                    values.length === 2 &&
                    points.length === 2 &&
                    values.every(finite)
                ) {
                    start = points[0];
                    end = points[1];
                }

                if (!start || !end) {
                    return;
                }

                const dx = end.x - start.x;

                ctx.save();

                ctx.beginPath();
                ctx.rect(
                    chart.chartArea.left,
                    chart.chartArea.top,
                    chart.chartArea.right - chart.chartArea.left,
                    chart.chartArea.bottom - chart.chartArea.top
                );
                ctx.clip();

                ctx.beginPath();
                ctx.moveTo(start.x, start.y);

                ctx.bezierCurveTo(
                    start.x + dx * 0.42,
                    start.y,
                    end.x - dx * 0.42,
                    end.y,
                    end.x,
                    end.y
                );

                ctx.strokeStyle = linePaint(
                    chart,
                    0,
                    single ? 0 : 1
                );

                ctx.lineWidth = 3;
                ctx.lineCap = 'round';
                ctx.stroke();

                // Hollow marker shows the reference minimum,
                // not an additional patient test result.
                if (single) {
                    ctx.beginPath();
                    ctx.arc(
                        start.x,
                        start.y,
                        5,
                        0,
                        Math.PI * 2
                    );

                    ctx.fillStyle = '#ffffff';
                    ctx.fill();

                    ctx.strokeStyle = REFERENCE;
                    ctx.lineWidth = 2;
                    ctx.stroke();
                }

                ctx.restore();
            },

            afterDatasetsDraw(chart) {
                const ctx = chart.ctx;
                const points = chart.getDatasetMeta(2).data;

                ctx.save();
                ctx.font = 'bold 13px Arial';
                ctx.textAlign = 'center';

                points.forEach((point, index) => {
                    if (!finite(values[index])) {
                        return;
                    }

                    ctx.fillStyle = colours[index];

                    ctx.fillText(
                        String(values[index]),
                        point.x,
                        Math.max(
                            chart.chartArea.top + 15,
                            point.y - 16
                        )
                    );
                });

                ctx.restore();
            }
        };

        return {
            single,
            datasets,
            classifications,
            annotations,
            min: minimum - padding,
            max: maximum + padding,
            plugin: curvePlugin
        };
    }

    root.HemaLabRangeChart = { build };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = { build };
    }

})(
    typeof window !== 'undefined'
        ? window
        : globalThis
);
