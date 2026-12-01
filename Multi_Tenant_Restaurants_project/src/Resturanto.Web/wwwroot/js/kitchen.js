/* ============================================================
   Kitchen display behaviour. Polls the server every 5 seconds;
   no websockets, so it also works behind any simple proxy.
   ============================================================ */
(function () {
    'use strict';

    var board = document.getElementById('kds-board');
    if (!board) return;

    var POLL_MS = 5000;

    var el = {
        board: board,
        branch: document.getElementById('kds-branch'),
        summary: document.getElementById('kds-summary'),
        connection: document.getElementById('kds-connection'),
        clock: document.getElementById('kds-clock'),
        toasts: document.getElementById('kds-toasts')
    };

    var tickets = [];
    var busy = false;
    var timer = null;

    function icons() {
        if (window.lucide && window.lucide.createIcons) window.lucide.createIcons();
    }

    function toast(message, isError) {
        var node = document.createElement('div');
        node.className = 'toast' + (isError ? ' toast--error' : '');
        node.innerHTML = '<i data-lucide="' + (isError ? 'alert-circle' : 'check-circle-2') + '"></i><span></span>';
        node.querySelector('span').textContent = message;
        el.toasts.appendChild(node);
        icons();
        window.setTimeout(function () {
            node.style.transition = 'opacity 200ms ease';
            node.style.opacity = '0';
            window.setTimeout(function () { node.remove(); }, 220);
        }, 3800);
    }

    function token() {
        var input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    function minutesSince(ms) {
        return Math.max(0, Math.floor((Date.now() - ms) / 60000));
    }

    function ago(ms) {
        var minutes = minutesSince(ms);
        if (minutes < 1) return 'just now';
        if (minutes === 1) return '1 min';
        return minutes + ' min';
    }

    function escapeHtml(value) {
        return String(value == null ? '' : value)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    function statusLabel(status) {
        if (status === 'Confirmed') return 'New order';
        if (status === 'Preparing') return 'Preparing';
        if (status === 'Ready') return 'Ready to serve';
        return status;
    }

    function nextAction(status) {
        if (status === 'Confirmed') return { status: 'Preparing', label: 'Start cooking', primary: true };
        if (status === 'Preparing') return { status: 'Ready', label: 'Mark ready', primary: true };
        if (status === 'Ready') return { status: 'Served', label: 'Picked up', primary: false };
        return null;
    }

    function ticketHtml(ticket) {
        var action = nextAction(ticket.status);
        var minutes = minutesSince(ticket.createdAtMs);
        var late = minutes >= 15 && ticket.status !== 'Ready';

        var items = ticket.items.map(function (item) {
            return '<div class="kds-item">' +
                '<span class="kds-item__qty">' + item.quantity + '×</span>' +
                '<span>' + escapeHtml(item.name) + '</span>' +
                (item.notes ? '<span class="kds-item__note">' + escapeHtml(item.notes) + '</span>' : '') +
                '</div>';
        }).join('');

        var where = ticket.tableNumber
            ? 'Table ' + escapeHtml(ticket.tableNumber)
            : (ticket.orderType === 'Delivery' ? 'Delivery' : 'Takeaway');

        return '<article class="kds-ticket' + (late ? ' is-late' : '') + '" data-status="' + ticket.status + '" data-order="' + ticket.orderId + '">' +
            '<div class="kds-ticket__head">' +
                '<div>' +
                    '<div class="kds-ticket__number">#' + String(ticket.orderNumber).padStart(4, '0') + '</div>' +
                    '<div class="kds-ticket__meta">' + where + ' · ' + escapeHtml(ticket.branchName) + '</div>' +
                '</div>' +
                '<span class="kds-ticket__time" data-created="' + ticket.createdAtMs + '">' + ago(ticket.createdAtMs) + '</span>' +
            '</div>' +
            '<div class="kds-ticket__items">' + items + '</div>' +
            (ticket.notes ? '<div class="kds-ticket__note">' + escapeHtml(ticket.notes) + '</div>' : '') +
            (action
                ? '<button type="button" class="kds-ticket__action' + (action.primary ? ' kds-ticket__action--primary' : '') + '" ' +
                    'data-advance="' + action.status + '" data-order="' + ticket.orderId + '">' +
                    '<i data-lucide="' + (action.status === 'Preparing' ? 'flame' : action.status === 'Ready' ? 'bell' : 'check') + '" class="sm"></i>' +
                    action.label + '</button>'
                : '') +
            '</article>';
    }

    function render() {
        var columns = { Confirmed: [], Preparing: [], Ready: [] };

        tickets.forEach(function (ticket) {
            if (columns[ticket.status]) columns[ticket.status].push(ticket);
        });

        Object.keys(columns).forEach(function (status) {
            var body = board.querySelector('[data-body="' + status + '"]');
            var count = board.querySelector('[data-count="' + status + '"]');
            var list = columns[status];

            count.textContent = list.length;

            if (list.length === 0) {
                body.innerHTML = '<div class="kds-col__empty">Nothing here.</div>';
            } else {
                body.innerHTML = list.map(ticketHtml).join('');
            }
        });

        el.summary.textContent = tickets.length === 0
            ? 'No open tickets'
            : tickets.length + (tickets.length === 1 ? ' ticket in the kitchen' : ' tickets in the kitchen');

        icons();
    }

    function load() {
        if (busy) return;
        busy = true;

        var query = el.branch && el.branch.value ? '?branchId=' + encodeURIComponent(el.branch.value) : '';

        fetch('/Kitchen/Board/Tickets' + query, { headers: { 'Accept': 'application/json' } })
            .then(function (response) {
                if (!response.ok) throw new Error('offline');
                return response.json();
            })
            .then(function (data) {
                tickets = data.tickets || [];
                render();
                if (el.connection) {
                    el.connection.textContent = 'live';
                    el.connection.style.color = '';
                }
            })
            .catch(function () {
                if (el.connection) {
                    el.connection.textContent = 'offline';
                    el.connection.style.color = 'var(--coral)';
                }
            })
            .finally(function () {
                busy = false;
            });
    }

    function advance(orderId, status, button) {
        button.disabled = true;

        fetch('/Kitchen/Board/Advance', {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'Accept': 'application/json',
                'RequestVerificationToken': token()
            },
            body: JSON.stringify({ orderId: orderId, status: status })
        })
            .then(function (response) { return response.json(); })
            .then(function (data) {
                if (!data.ok) {
                    toast(data.error || 'The ticket could not be updated.', true);
                    button.disabled = false;
                    return;
                }

                load();
            })
            .catch(function () {
                toast('The kitchen screen lost the connection.', true);
                button.disabled = false;
            });
    }

    board.addEventListener('click', function (event) {
        var button = event.target.closest('[data-advance]');
        if (!button) return;

        advance(
            parseInt(button.getAttribute('data-order'), 10),
            button.getAttribute('data-advance'),
            button);
    });

    if (el.branch) {
        el.branch.addEventListener('change', function () {
            var url = new URL(window.location.href);
            if (el.branch.value) url.searchParams.set('branchId', el.branch.value);
            else url.searchParams.delete('branchId');
            window.history.replaceState({}, '', url);
            load();
        });
    }

    function tick() {
        if (el.clock) {
            el.clock.textContent = new Date().toLocaleTimeString('en-GB', {
                hour: '2-digit',
                minute: '2-digit'
            });
        }

        board.querySelectorAll('[data-created]').forEach(function (node) {
            node.textContent = ago(parseInt(node.getAttribute('data-created'), 10));
        });
    }

    document.addEventListener('visibilitychange', function () {
        if (document.hidden) {
            window.clearInterval(timer);
            timer = null;
        } else {
            load();
            if (!timer) timer = window.setInterval(load, POLL_MS);
        }
    });

    tick();
    load();
    timer = window.setInterval(load, POLL_MS);
    window.setInterval(tick, 20000);
})();
