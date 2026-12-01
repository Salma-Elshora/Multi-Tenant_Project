/* ============================================================
   POS terminal behaviour.
   The cart lives in memory; prices and availability always come
   from the server. Checkout posts one JSON body and the server
   re-reads every price before saving the order.
   ============================================================ */
(function () {
    'use strict';

    var root = document.getElementById('pos-grid');
    if (!root) return;

    var config = window.POS_CONFIG || {};

    var state = {
        branchId: config.branchId || 0,
        menuUrl: config.menuUrl || '/Pos/Terminal/Menu',
        tablesUrl: config.tablesUrl || '/Pos/Terminal/Tables',
        checkoutUrl: config.checkoutUrl || '/Pos/Terminal/Checkout',
        categories: [],
        items: [],
        cart: new Map(),
        type: 'Takeaway',
        method: 'Cash',
        activeCategory: null,
        search: '',
        tables: [],
        busy: false
    };

    var el = {
        grid: root,
        cats: document.getElementById('pos-cats'),
        count: document.getElementById('pos-count'),
        search: document.getElementById('pos-search'),
        lines: document.getElementById('pos-lines'),
        lineCount: document.getElementById('pos-line-count'),
        subtotal: document.getElementById('pos-subtotal'),
        discount: document.getElementById('pos-discount'),
        total: document.getElementById('pos-total'),
        tableWrap: document.getElementById('pos-table-wrap'),
        table: document.getElementById('pos-table'),
        customer: document.getElementById('pos-customer'),
        phone: document.getElementById('pos-phone'),
        address: document.getElementById('pos-address'),
        addressWrap: document.getElementById('pos-delivery-wrap'),
        notes: document.getElementById('pos-notes'),
        branch: document.getElementById('pos-branch'),
        branchLabel: document.getElementById('pos-branch-label'),
        charge: document.getElementById('pos-charge'),
        send: document.getElementById('pos-send'),
        receipt: document.getElementById('pos-receipt'),
        receiptTitle: document.getElementById('pos-receipt-title'),
        receiptNumber: document.getElementById('pos-receipt-number'),
        receiptMeta: document.getElementById('pos-receipt-meta'),
        receiptNext: document.getElementById('pos-receipt-next'),
        toasts: document.getElementById('pos-toasts'),
        clock: document.getElementById('pos-clock')
    };

    var money = new Intl.NumberFormat('en-US', {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });

    function format(value) {
        return money.format(value || 0);
    }

    function icons() {
        if (window.lucide && window.lucide.createIcons) window.lucide.createIcons();
    }

    function toast(message, isError) {
        var node = document.createElement('div');
        node.className = 'toast' + (isError ? ' toast--error' : '');
        node.setAttribute('role', isError ? 'alert' : 'status');
        node.innerHTML = '<i data-lucide="' + (isError ? 'alert-circle' : 'check-circle-2') + '"></i><span></span>';
        node.querySelector('span').textContent = message;
        el.toasts.appendChild(node);
        icons();
        window.setTimeout(function () {
            node.style.transition = 'opacity 200ms ease';
            node.style.opacity = '0';
            window.setTimeout(function () { node.remove(); }, 220);
        }, 4200);
    }

    function token() {
        var input = document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    // ------------------------------------------------------------ catalogue

    function loadMenu() {
        el.grid.innerHTML = '<div class="pos-empty">Loading the menu…</div>';

        return fetch(state.menuUrl + '?branchId=' + encodeURIComponent(state.branchId), {
            headers: { 'Accept': 'application/json' }
        })
            .then(function (response) {
                if (!response.ok) throw new Error('The menu could not be loaded.');
                return response.json();
            })
            .then(function (data) {
                if (data.error) throw new Error(data.error);

                state.categories = data.categories || [];
                state.items = [];
                state.categories.forEach(function (category) {
                    category.items.forEach(function (item) {
                        item.categoryName = category.name;
                        state.items.push(item);
                    });
                });

                state.activeCategory = null;
                el.branchLabel.textContent = data.branchName || 'Branch';
                renderCategories();
                renderGrid();
            })
            .catch(function (error) {
                el.grid.innerHTML = '<div class="pos-empty">' + escapeHtml(error.message) + '</div>';
            });
    }

    function renderCategories() {
        el.cats.innerHTML = '';

        var all = document.createElement('button');
        all.type = 'button';
        all.className = 'pos-cat' + (state.activeCategory === null ? ' is-active' : '');
        all.textContent = 'All';
        all.addEventListener('click', function () {
            state.activeCategory = null;
            renderCategories();
            renderGrid();
        });
        el.cats.appendChild(all);

        state.categories.forEach(function (category) {
            var button = document.createElement('button');
            button.type = 'button';
            button.className = 'pos-cat' + (state.activeCategory === category.categoryId ? ' is-active' : '');
            button.textContent = category.name;
            button.addEventListener('click', function () {
                state.activeCategory = category.categoryId;
                renderCategories();
                renderGrid();
            });
            el.cats.appendChild(button);
        });
    }

    function visibleItems() {
        var term = state.search.trim().toLowerCase();

        return state.items.filter(function (item) {
            if (state.activeCategory !== null && item.categoryId !== state.activeCategory) return false;
            if (!term) return true;
            return item.name.toLowerCase().indexOf(term) !== -1;
        });
    }

    function renderGrid() {
        var items = visibleItems();
        el.grid.innerHTML = '';

        el.count.textContent = items.length + (items.length === 1 ? ' item' : ' items');

        if (items.length === 0) {
            el.grid.innerHTML = '<div class="pos-empty">' +
                (state.items.length === 0
                    ? 'The menu is empty. Add categories and items in the dashboard first.'
                    : 'Nothing matches this search.') +
                '</div>';
            return;
        }

        items.forEach(function (item) {
            var button = document.createElement('button');
            button.type = 'button';
            button.className = 'pos-item';
            button.disabled = !item.isAvailable;
            button.setAttribute('aria-label', item.name + ', ' + format(item.price) + ' EGP');

            button.innerHTML =
                '<span class="pos-item__name">' + escapeHtml(item.name) + '</span>' +
                (item.description ? '<span class="pos-item__desc">' + escapeHtml(item.description) + '</span>' : '') +
                '<span class="pos-item__price">' + format(item.price) + '<span>EGP</span></span>' +
                (item.isAvailable
                    ? '<span class="pos-item__add"><i data-lucide="plus" class="sm"></i></span>'
                    : '<span class="pos-item__soldout">SOLD OUT</span>');

            if (item.isAvailable) {
                button.addEventListener('click', function () { addItem(item); });
            }

            el.grid.appendChild(button);
        });

        icons();
    }

    // ------------------------------------------------------------ cart

    function addItem(item) {
        var line = state.cart.get(item.menuItemId);

        if (line) {
            line.quantity += 1;
        } else {
            state.cart.set(item.menuItemId, { item: item, quantity: 1 });
        }

        renderCart();
    }

    function changeQuantity(menuItemId, delta) {
        var line = state.cart.get(menuItemId);
        if (!line) return;

        line.quantity += delta;

        if (line.quantity <= 0) state.cart.delete(menuItemId);

        renderCart();
    }

    function subtotal() {
        var total = 0;
        state.cart.forEach(function (line) {
            total += line.item.price * line.quantity;
        });
        return Math.round(total * 100) / 100;
    }

    function discount() {
        var value = parseFloat(el.discount.value);
        if (isNaN(value) || value < 0) return 0;
        return Math.min(Math.round(value * 100) / 100, subtotal());
    }

    function total() {
        return Math.max(0, Math.round((subtotal() - discount()) * 100) / 100);
    }

    function renderCart() {
        el.lines.innerHTML = '';

        if (state.cart.size === 0) {
            el.lines.innerHTML = '<div class="pos-cart__empty"><i data-lucide="shopping-basket"></i>' +
                '<span>Tap an item to start the order.</span></div>';
        } else {
            state.cart.forEach(function (line) {
                var row = document.createElement('div');
                row.className = 'pos-line';

                row.innerHTML =
                    '<div>' +
                        '<div class="pos-line__name">' + escapeHtml(line.item.name) + '</div>' +
                        '<div class="pos-line__meta">' + format(line.item.price) + ' × ' + line.quantity + '</div>' +
                    '</div>' +
                    '<div class="pos-line__right">' +
                        '<div class="pos-line__total">' + format(line.item.price * line.quantity) + '</div>' +
                        '<div class="pos-qty">' +
                            '<button type="button" data-dec aria-label="Remove one"><i data-lucide="minus" class="sm"></i></button>' +
                            '<span>' + line.quantity + '</span>' +
                            '<button type="button" data-inc aria-label="Add one"><i data-lucide="plus" class="sm"></i></button>' +
                        '</div>' +
                    '</div>';

                row.querySelector('[data-dec]').addEventListener('click', function () {
                    changeQuantity(line.item.menuItemId, -1);
                });

                row.querySelector('[data-inc]').addEventListener('click', function () {
                    changeQuantity(line.item.menuItemId, 1);
                });

                el.lines.appendChild(row);
            });
        }

        var count = 0;
        state.cart.forEach(function (line) { count += line.quantity; });
        el.lineCount.textContent = count + (count === 1 ? ' item' : ' items');

        el.subtotal.textContent = format(subtotal());
        el.total.textContent = format(total());
        icons();
    }

    // ------------------------------------------------------------ order type

    function setType(type) {
        state.type = type;

        document.querySelectorAll('.pos-type').forEach(function (button) {
            button.classList.toggle('is-active', button.getAttribute('data-type') === type);
        });

        el.tableWrap.hidden = type !== 'DineIn';
        el.addressWrap.hidden = type !== 'Delivery';

        if (type === 'DineIn' && state.tables.length === 0) {
            el.table.innerHTML = '<option value="">No tables — add them in the dashboard</option>';
        }
    }

    function loadTables() {
        return fetch(state.tablesUrl + '?branchId=' + encodeURIComponent(state.branchId), {
            headers: { 'Accept': 'application/json' }
        })
            .then(function (response) { return response.json(); })
            .then(function (tables) {
                state.tables = tables || [];
                el.table.innerHTML = '<option value="">Choose a table…</option>';

                state.tables.forEach(function (table) {
                    var option = document.createElement('option');
                    option.value = table.tableId;
                    option.textContent = 'Table ' + table.tableNumber +
                        ' · ' + table.capacity + ' seats' +
                        (table.isOccupied ? ' · busy ' + (table.openOrderNumber || '') : '');
                    option.disabled = table.isOccupied;
                    el.table.appendChild(option);
                });

                if (state.type === 'DineIn' && state.tables.length === 0) {
                    el.table.innerHTML = '<option value="">No tables — add them in the dashboard</option>';
                }
            })
            .catch(function () {
                el.table.innerHTML = '<option value="">Tables could not be loaded</option>';
            });
    }

    // ------------------------------------------------------------ checkout

    function buildRequest() {
        var lines = [];
        state.cart.forEach(function (line) {
            lines.push({ menuItemId: line.item.menuItemId, quantity: line.quantity });
        });

        return {
            branchId: state.branchId,
            orderType: state.type,
            tableId: state.type === 'DineIn' && el.table.value ? parseInt(el.table.value, 10) : null,
            customerName: el.customer.value.trim() || null,
            customerPhone: el.phone.value.trim() || null,
            deliveryAddress: state.type === 'Delivery' ? (el.address.value.trim() || null) : null,
            notes: el.notes.value.trim() || null,
            discountAmount: discount(),
            paymentMethod: state.method,
            lines: lines
        };
    }

    function validate() {
        if (state.cart.size === 0) return 'Add at least one item first.';
        if (state.type === 'DineIn' && !el.table.value) return 'Choose a table for a dine-in order.';
        if (state.type === 'Delivery' && !el.address.value.trim()) return 'Enter the delivery address.';
        return null;
    }

    function submit(paymentMethod) {
        if (state.busy) return;

        var problem = validate();
        if (problem) {
            toast(problem, true);
            return;
        }

        var body = buildRequest();
        body.paymentMethod = paymentMethod;

        state.busy = true;
        el.charge.disabled = true;
        el.send.disabled = true;

        fetch(state.checkoutUrl, {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'Accept': 'application/json',
                'RequestVerificationToken': token()
            },
            body: JSON.stringify(body)
        })
            .then(function (response) {
                return response.json().then(function (data) {
                    return { ok: response.ok, data: data };
                });
            })
            .then(function (result) {
                if (!result.data.ok) {
                    toast(result.data.error || 'The order could not be saved.', true);
                    return;
                }

                showReceipt(result.data);
                resetOrder();
                loadTables();
            })
            .catch(function () {
                toast('The terminal lost the connection. Try again.', true);
            })
            .finally(function () {
                state.busy = false;
                el.charge.disabled = false;
                el.send.disabled = false;
            });
    }

    function showReceipt(data) {
        el.receiptTitle.textContent = data.paid ? 'Payment received' : 'Sent to the kitchen';
        el.receiptNumber.textContent = '#' + String(data.orderNumber).padStart(4, '0');
        el.receiptMeta.textContent = data.paid
            ? format(data.total) + ' EGP charged'
            : format(data.total) + ' EGP due — order is open';
        el.receipt.showModal();
        icons();
    }

    function resetOrder() {
        state.cart.clear();
        el.discount.value = '0';
        el.notes.value = '';
        el.customer.value = '';
        el.phone.value = '';
        el.address.value = '';
        el.table.value = '';
        renderCart();
    }

    // ------------------------------------------------------------ events

    document.querySelectorAll('.pos-type').forEach(function (button) {
        button.addEventListener('click', function () {
            setType(button.getAttribute('data-type'));
        });
    });

    document.querySelectorAll('.pos-pay button').forEach(function (button) {
        button.addEventListener('click', function () {
            state.method = button.getAttribute('data-method');
            document.querySelectorAll('.pos-pay button').forEach(function (other) {
                other.classList.toggle('is-active', other === button);
            });
        });
    });

    el.search.addEventListener('input', function () {
        state.search = el.search.value;
        renderGrid();
    });

    el.discount.addEventListener('input', function () {
        el.total.textContent = format(total());
    });

    el.charge.addEventListener('click', function () { submit(state.method); });
    el.send.addEventListener('click', function () { submit(null); });

    el.receiptNext.addEventListener('click', function () {
        el.receipt.close();
        el.search.focus();
    });

    if (el.branch) {
        el.branch.addEventListener('change', function () {
            if (state.cart.size > 0 && !window.confirm('Switching branch clears the current order. Continue?')) {
                el.branch.value = String(state.branchId);
                return;
            }

            state.branchId = parseInt(el.branch.value, 10);
            state.cart.clear();
            resetOrder();
            renderCart();

            var url = new URL(window.location.href);
            url.searchParams.set('branchId', state.branchId);
            window.history.replaceState({}, '', url);

            loadMenu();
            loadTables();
        });
    }

    function tick() {
        if (!el.clock) return;
        el.clock.textContent = new Date().toLocaleTimeString('en-GB', {
            hour: '2-digit',
            minute: '2-digit'
        });
    }

    function escapeHtml(value) {
        return String(value == null ? '' : value)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    setType('Takeaway');
    renderCart();
    loadMenu();
    loadTables();
    tick();
    window.setInterval(tick, 15000);
})();
