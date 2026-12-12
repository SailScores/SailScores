// Regatta create and edit: choosing a start or end date while the other is empty fills the
// other in, a day later or a day earlier. A start after the end, or an end before the start,
// moves the other to the same day: a one-day event.
(function () {
    'use strict';

    function shift(value, days) {
        const [y, m, d] = value.split('-').map(Number);
        const date = new Date(Date.UTC(y, m - 1, d + days));
        return date.toISOString().slice(0, 10);
    }

    function fillOther(changed, other, days) {
        if (!changed.value) {
            return;
        }
        // ISO dates compare as strings.
        const crossed = other.value && (days > 0 ? changed.value > other.value : changed.value < other.value);
        if (!other.value || crossed) {
            other.value = other.value ? changed.value : shift(changed.value, days);
            other.dispatchEvent(new Event('change', { bubbles: true }));
        }
    }

    document.addEventListener('DOMContentLoaded', function () {
        const start = document.getElementById('StartDate');
        const end = document.getElementById('EndDate');
        if (!start || !end) {
            return;
        }
        start.addEventListener('change', function () { fillOther(start, end, 1); });
        end.addEventListener('change', function () { fillOther(end, start, -1); });
    });
})();
