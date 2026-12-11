let orders = [];
let categories = [];
let invoices = [];
let payments = [];
let currentPage = 'orders';
let ticker = null;
let selectedCategory = 'Все';

const $ = id => document.getElementById(id);

const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({
    '&': '&amp;',
    '<': '&lt;',
    '>': '&gt;',
    '"': '&quot;',
    "'": '&#39;'
}[c]));

async function api(url, opts = {}) {
    const r = await fetch(url, {
        headers: { 'Content-Type': 'application/json' },
        ...opts
    });

    if (!r.ok) {
        let msg = await r.text();
        try { msg = JSON.parse(msg); } catch {}
        throw new Error(typeof msg === 'string' ? msg : JSON.stringify(msg));
    }

    return r.status === 204 ? null : r.json();
}

const money = n =>
    Number(n || 0).toLocaleString('ru-RU', {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    }) + ' ₽';

const date = s => s ? new Date(s).toLocaleString('ru-RU') : '—';

function shortDate(s) {
    return s ? s.split('T')[0] : '—';
}

async function load() {
    orders = await api('/api/orders');

    try {
        categories = await api('/api/categories');
    } catch {
        categories = [];
    }

    try {
        invoices = await api('/api/invoices');
    } catch {
        invoices = [];
    }

    try {
        payments = await api('/api/payments');
    } catch {
        payments = [];
    }

    render();
    fillCategories();
}

function showPage(name) {
    currentPage = name;

    document.querySelectorAll('.page').forEach(x =>
        x.classList.add('hidden')
    );

    const page = $('page-' + name);
    if (page) page.classList.remove('hidden');

    document.querySelectorAll('.nav').forEach(x =>
        x.classList.toggle('active', x.dataset.page === name)
    );

    render();
}

function toggleMenu() {
    $('userMenu').classList.toggle('hidden');
}

function closeModal(id) {
    const modal = $(id);
    if (modal) modal.classList.add('hidden');
}

function fillCategories() {
    const s = $('category');
    if (!s) return;

    s.innerHTML =
        '<option value="">Без категории</option>' +
        categories.map(c =>
            `<option value="${esc(c)}">${esc(c)}</option>`
        ).join('');
}

function fillInvoiceOrders(selected = '') {
    const select = $('invoiceOrder');
    if (!select) return;

    if (!orders.length) {
        select.innerHTML = '<option value="">Нет доступных заказов</option>';
        return;
    }

    select.innerHTML =
        '<option value="">Выберите заказ</option>' +
        orders.map(o => `
            <option value="${esc(o.id)}"
                ${String(o.id) === String(selected) ? 'selected' : ''}>
                ${esc(o.title)} — ${esc(o.customer)} (${money(o.price)})
            </option>
        `).join('');

    select.onchange = updateInvoiceAmount;
}

function updateInvoiceAmount() {
    const select = $('invoiceOrder');
    if (!select) return;

    const selectedId = select.value;
    const order = orders.find(o => String(o.id) === String(selectedId));

    if (!order) {
        $('invoiceAmount').value = '';
        return;
    }

    $('invoiceAmount').value = order.price ?? 0;

    if (!$('invoiceNote').value) {
        $('invoiceNote').value = order.title || '';
    }
}

function formatTime(seconds) {
    seconds = Math.max(0, seconds || 0);

    const h = Math.floor(seconds / 3600);
    const m = Math.floor(seconds % 3600 / 60);
    const s = seconds % 60;

    return [h, m, s].map(x =>
        String(x).padStart(2, '0')
    ).join(':');
}

function elapsed(o) {
    return (o.elapsedSeconds || 0) +
        (o.startedAt
            ? Math.max(0, Math.floor(
                (Date.now() - new Date(o.startedAt).getTime()) / 1000
            ))
            : 0);
}

function orderRow(o) {
    return `
        <div class="order-row">
            <div class="order-main">
                <div class="order-title">${esc(o.title)}</div>
                <div class="order-meta">
                    ${esc(o.customer)} ·
                    ${esc(o.category || 'Без категории')} ·
                    срок: ${esc(o.deadline || 'не указан')}
                </div>
            </div>
            <div class="order-price">${money(o.price)}</div>
            <div class="status">${esc(o.status)}</div>
            ${o.status === 'Активный'
                ? `<div class="time">${formatTime(elapsed(o))}</div>`
                : ''}
            <div class="actions">
                <button class="small" onclick="details('${o.id}')">
                    Открыть
                </button>
            </div>
        </div>
    `;
}

function renderList(id, list) {
    const element = $(id);
    if (!element) return;

    element.innerHTML = list.length
        ? list.map(orderRow).join('')
        : '<div class="empty">Пока здесь ничего нет.</div>';
}

function render() {
    renderList(
        'ordersList',
        orders.filter(o =>
            o.status === 'Новый' &&
            (selectedCategory === 'Все' || o.category === selectedCategory)
        )
    );

    renderList(
        'activeList',
        orders.filter(o => o.status === 'Активный')
    );

    renderList(
        'doneList',
        orders.filter(o => o.status === 'Завершённый')
    );

    const manageList = $('manageList');

    if (manageList) {
        manageList.innerHTML = orders.length
            ? orders.map(orderRow).join('')
            : '<div class="empty">Заказов пока нет.</div>';
    }

    renderCategories();
    renderCategoryFilters();
    renderInvoices();
}

function renderCategoryFilters() {
    const element = $('categoryFilters');
    if (!element) return;

    const names = ['Все', ...categories];

    element.innerHTML = names.map(name => `
        <button class="category-filter ${selectedCategory === name ? 'selected' : ''}"
            onclick="selectCategory('${esc(name)}')">
            ${esc(name)}
        </button>
    `).join('');
}

function selectCategory(name) {
    selectedCategory = name;
    render();
}

function renderCategories() {
    const element = $('categoriesList');
    if (!element) return;

    element.innerHTML = categories.length
        ? categories.map(c => `
            <div class="category-row">
                <span>${esc(c)}</span>
                <button class="small"
                    onclick="deleteCategory('${encodeURIComponent(c)}')">
                    Удалить
                </button>
            </div>
        `).join('')
        : '<div class="empty">Категорий пока нет. Добавьте первую категорию выше.</div>';
}

function statusClass(s) {
    return s === 'Оплачен'
        ? 'success'
        : s === 'Ошибка оплаты'
            ? 'failed'
            : 'pending';
}

function renderInvoices() {
    const summary = $('invoiceSummary');
    const invoiceList = $('invoiceList');
    const paymentList = $('paymentList');

    const paid = invoices
        .filter(i => i.status === 'Оплачен')
        .reduce((a, i) => a + Number(i.amount), 0);

    const waiting = invoices
        .filter(i => i.status === 'Ожидает оплаты')
        .reduce((a, i) => a + Number(i.amount), 0);

    if (summary) {
        summary.innerHTML = `
            <div class="summary-card">
                <span>Всего счетов</span>
                <b>${invoices.length}</b>
            </div>
            <div class="summary-card">
                <span>Оплачено</span>
                <b>${money(paid)}</b>
            </div>
            <div class="summary-card">
                <span>Ожидает оплаты</span>
                <b>${money(waiting)}</b>
            </div>
        `;
    }

    if (invoiceList) {
        invoiceList.innerHTML = invoices.length
            ? invoices.map(i => {
                const o = orders.find(x =>
                    String(x.id) === String(i.orderId)
                );

                return `
                    <article class="invoice-card">
                        <div class="invoice-info">
                            <div class="invoice-number">${esc(i.number)}</div>
                            <h3>${esc(o?.title || 'Заказ удалён')}</h3>
                            <div class="order-meta">
                                ${esc(o?.customer || '')} ·
                                ${esc(i.note || 'Без назначения')} ·
                                создан ${date(i.createdAt)}
                            </div>
                            <div class="order-meta">
                                Срок оплаты: ${esc(i.dueDate || 'не указан')}
                            </div>
                        </div>

                        <div class="invoice-side">
                            <b class="invoice-amount">${money(i.amount)}</b>
                            <span class="payment-status ${statusClass(i.status)}">
                                ${esc(i.status)}
                            </span>
                        </div>

                        <div class="invoice-buttons">
                            <button class="small"
                                onclick="openInvoiceDetails('${i.id}')">
                                Открыть счёт
                            </button>

                            ${i.status !== 'Оплачен' ? `
                                <button class="small"
                                    onclick="simulatePayment('${i.id}', true)">
                                    Имитировать успешную оплату
                                </button>

                                <button class="small danger-button"
                                    onclick="simulatePayment('${i.id}', false)">
                                    Имитировать ошибку
                                </button>
                            ` : ''}

                            <button class="small"
                                onclick="deleteInvoice('${i.id}')">
                                Удалить
                            </button>
                        </div>
                    </article>
                `;
            }).join('')
            : '<div class="empty">Счетов пока нет. Создайте первый счёт.</div>';
    }

    if (paymentList) {
        paymentList.innerHTML = payments.length
            ? payments.map(p => `
                <div class="payment-row">
                    <div>
                        <b>${esc(p.invoiceNumber)}</b>
                        <div class="order-meta">
                            ${date(p.createdAt)} · ${esc(p.message)}
                        </div>
                    </div>
                    <b>${money(p.amount)}</b>
                    <span class="payment-status ${p.status === 'Успешно' ? 'success' : 'failed'}">
                        ${esc(p.status)}
                    </span>
                </div>
            `).join('')
            : '<div class="empty">Платежей пока нет.</div>';
    }
}

function openOrder(o = null) {
    $('orderModalTitle').textContent =
        o ? 'Редактировать заказ' : 'Новый заказ';

    $('orderId').value = o?.id || '';
    $('customer').value = o?.customer || '';
    $('title').value = o?.title || '';
    $('category').value = o?.category || '';
    $('price').value = o?.price ?? '';
    $('deadline').value = o?.deadline || '';
    $('description').value = o?.description || '';

    $('orderModal').classList.remove('hidden');
}

async function saveOrder(e) {
    e.preventDefault();

    try {
        const id = $('orderId').value;

        const data = {
            customer: $('customer').value,
            title: $('title').value,
            category: $('category').value,
            price: Number($('price').value),
            deadline: $('deadline').value,
            description: $('description').value
        };

        await api(id ? '/api/orders/' + id : '/api/orders', {
            method: id ? 'PUT' : 'POST',
            body: JSON.stringify(data)
        });

        closeModal('orderModal');
        await load();
    } catch (e) {
        alert('Не удалось сохранить заказ: ' + e.message);
    }
}

function details(id) {
    const o = orders.find(x => String(x.id) === String(id));
    if (!o) return;

    const related = invoices.filter(i =>
        String(i.orderId) === String(id)
    );

    const history = o.history || [{
        status: o.status,
        at: o.createdAt,
        note: 'Заказ создан'
    }];

    $('detailContent').innerHTML = `
        <div class="detail-hero">
            <div class="eyebrow">
                ЗАКАЗ #${esc(String(o.id).slice(0, 8).toUpperCase())}
            </div>
            <h2>${esc(o.title)}</h2>
            <span class="detail-status">${esc(o.status)}</span>
        </div>

        <div class="detail-grid">
            <div class="detail-line">
                <div class="detail-label">ЗАКАЗЧИК</div>
                <b>${esc(o.customer)}</b>
            </div>

            <div class="detail-line">
                <div class="detail-label">КАТЕГОРИЯ</div>
                ${esc(o.category || 'Без категории')}
            </div>

            <div class="detail-line">
                <div class="detail-label">СТОИМОСТЬ</div>
                <b>${money(o.price)}</b>
            </div>

            <div class="detail-line">
                <div class="detail-label">СРОК ВЫПОЛНЕНИЯ</div>
                ${esc(o.deadline || 'Не указан')}
            </div>

            <div class="detail-line">
                <div class="detail-label">ДАТА СОЗДАНИЯ</div>
                ${date(o.createdAt)}
            </div>

            ${o.status === 'Активный' ? `
                <div class="detail-line">
                    <div class="detail-label">ВРЕМЯ В РАБОТЕ</div>
                    <b class="time">${formatTime(elapsed(o))}</b>
                </div>
            ` : ''}
        </div>

        <div class="detail-description">
            <div class="detail-label">ОПИСАНИЕ ЗАДАЧИ</div>
            <p>${esc(o.description || 'Заказчик не добавил описание.')}</p>
        </div>

        <div class="section-caption">История заказа</div>

        <div class="timeline">
            ${history.slice().reverse().map(h => `
                <div class="timeline-item">
                    <b>${esc(h.status)}</b>
                    <span>${date(h.at)}</span>
                    <small>${esc(h.note || '')}</small>
                </div>
            `).join('')}
        </div>

        <div class="section-caption">Счета по заказу</div>

        <div>
            ${related.length
                ? related.map(i => `
                    <div class="related-invoice">
                        <span>${esc(i.number)} · ${money(i.amount)}</span>
                        <span class="payment-status ${statusClass(i.status)}">
                            ${esc(i.status)}
                        </span>
                    </div>
                `).join('')
                : '<div class="order-meta">Счета ещё не создавались.</div>'
            }
        </div>

        <div class="detail-actions">
            ${o.status === 'Новый' ? `
                <button class="primary"
                    onclick="setStatus('${id}', 'Активный')">
                    Взять в работу
                </button>

                <button class="small"
                    onclick="setStatus('${id}', 'Отклонённый')">
                    Отклонить
                </button>
            ` : ''}

            ${o.status === 'Активный' ? `
                <button class="primary"
                    onclick="setStatus('${id}', 'Завершённый')">
                    Завершить заказ
                </button>
            ` : ''}

            ${related.length
                ? `<button class="small" onclick="showPage('invoices')">Перейти к счетам</button>`
                : `<button class="small" onclick="createInvoiceFor('${id}')">Создать счёт</button>`
            }

            <button class="small" onclick="editOrder('${id}')">
                Редактировать
            </button>

            <button class="small danger-button"
                onclick="removeOrder('${id}')">
                Удалить
            </button>
        </div>
    `;

    $('detailModal').classList.remove('hidden');
}

function editOrder(id) {
    const o = orders.find(x => String(x.id) === String(id));
    closeModal('detailModal');
    openOrder(o);
}

async function setStatus(id, status) {
    try {
        const result = await api(`/api/orders/${id}/status`, {
            method: 'POST',
            body: JSON.stringify({ status })
        });

        closeModal('detailModal');
        await load();

        if (status === 'Завершённый') {
            let invoice = invoices.find(i =>
                String(i.orderId) === String(id)
            );

            if (!invoice && result?.invoice) {
                invoice = result.invoice;
            }

            if (!invoice) {
                try {
                    const created = await api('/api/invoices', {
                        method: 'POST',
                        body: JSON.stringify({
                            orderId: id,
                            amount: Number(orders.find(o =>
                                String(o.id) === String(id)
                            )?.price || 0),
                            dueDate: '',
                            note: 'Оплата завершённого заказа'
                        })
                    });

                    if (created) invoice = created;
                    await load();
                } catch (e) {
                    alert('Заказ завершён, но счёт автоматически создать не удалось: ' + e.message);
                    details(id);
                    return;
                }
            }

            alert('Заказ завершён. Счёт создан.');
            showPage('invoices');
        } else {
            details(id);
        }
    } catch (e) {
        alert('Не удалось изменить статус заказа: ' + e.message);
    }
}

async function removeOrder(id) {
    if (!confirm('Удалить заказ? Связанные счета сохранятся в истории.')) return;

    try {
        await api('/api/orders/' + id, { method: 'DELETE' });
        closeModal('detailModal');
        await load();
    } catch (e) {
        alert(e.message);
    }
}

async function addCategory(e) {
    e.preventDefault();

    try {
        await api('/api/categories', {
            method: 'POST',
            body: JSON.stringify({
                name: $('categoryName').value
            })
        });

        $('categoryName').value = '';
        await load();
    } catch (e) {
        alert(e.message);
    }
}

async function deleteCategory(name) {
    try {
        await api('/api/categories/' + name, {
            method: 'DELETE'
        });

        await load();
    } catch (e) {
        alert(e.message);
    }
}

function openInvoiceDetails(id) {
    const i = invoices.find(x => String(x.id) === String(id));
    if (!i) return;

    const o = orders.find(x =>
        String(x.id) === String(i.orderId)
    );

    $('invoiceViewContent').innerHTML = `
        <div class="invoice-document">
            <div class="invoice-doc-top">
                <div>
                    <div class="invoice-doc-brand">
                        LANEprojects<span>.</span>
                    </div>
                    <div class="invoice-doc-subtitle">
                        Сервис управления проектами
                    </div>
                </div>

                <div class="invoice-doc-number">
                    <span>СЧЁТ НА ОПЛАТУ</span>
                    <b>${esc(i.number)}</b>
                    <small>от ${date(i.createdAt)}</small>
                </div>
            </div>

            <div class="invoice-doc-status">
                <span>Статус счёта</span>
                <b class="payment-status ${statusClass(i.status)}">
                    ${esc(i.status)}
                </b>
            </div>

            <div class="invoice-doc-parties">
                <div>
                    <span>ИСПОЛНИТЕЛЬ</span>
                    <b>LANEprojects</b>
                    <small>Счёт сформирован администратором</small>
                </div>

                <div>
                    <span>ЗАКАЗЧИК</span>
                    <b>${esc(o?.customer || 'Заказ удалён')}</b>
                    <small>Заказ: ${esc(o?.title || '—')}</small>
                </div>
            </div>

            <div class="invoice-doc-table">
                <div class="invoice-doc-table-head">
                    <span>Наименование услуги</span>
                    <span>Сумма</span>
                </div>

                <div class="invoice-doc-table-row">
                    <div>
                        <b>${esc(i.note || o?.title || 'Работы по заказу')}</b>
                        <small>${esc(o?.description || 'Оплата работ по выбранному заказу.')}</small>
                    </div>
                    <b>${money(i.amount)}</b>
                </div>
            </div>

            <div class="invoice-doc-total">
                <span>Итого к оплате</span>
                <b>${money(i.amount)}</b>
            </div>

            <div class="invoice-doc-bottom">
                <div>
                    <span>СРОК ОПЛАТЫ</span>
                    <b>${esc(i.dueDate || 'Не установлен')}</b>
                </div>

                <div>
                    <span>ДАТА ОПЛАТЫ</span>
                    <b>${i.paidAt ? date(i.paidAt) : '—'}</b>
                </div>
            </div>

            <div class="invoice-doc-note">
                Документ сформирован внутри учебного проекта LANEprojects.
                Оплата является демонстрационной, реальные денежные средства не списываются.
            </div>
        </div>
    `;

    $('invoiceViewModal').classList.remove('hidden');
}

function openInvoice(orderId = '') {
    if (!orders.length) {
        alert('Сначала создайте заказ.');
        return;
    }

    fillInvoiceOrders(orderId);

    $('invoiceAmount').value = '';
    $('invoiceDue').value = '';
    $('invoiceNote').value = '';

    if (orderId) {
        updateInvoiceAmount();
    }

    $('invoiceModal').classList.remove('hidden');
}

function createInvoiceFor(id) {
    closeModal('detailModal');
    openInvoice(id);
}

async function saveInvoice(e) {
    e.preventDefault();

    const orderId = $('invoiceOrder').value;
    const order = orders.find(o => String(o.id) === String(orderId));

    if (!orderId || !order) {
        alert('Выберите заказ.');
        return;
    }

    const existing = invoices.find(i =>
        String(i.orderId) === String(orderId)
    );

    if (existing) {
        alert('Для этого заказа уже существует счёт.');
        return;
    }

    const amount = Number($('invoiceAmount').value);

    if (!Number.isFinite(amount) || amount <= 0) {
        alert('Укажите корректную сумму счёта.');
        return;
    }

    try {
        await api('/api/invoices', {
            method: 'POST',
            body: JSON.stringify({
                orderId,
                amount,
                dueDate: $('invoiceDue').value,
                note: $('invoiceNote').value || order.title
            })
        });

        closeModal('invoiceModal');
        await load();
        showPage('invoices');
    } catch (e) {
        alert('Не удалось создать счёт: ' + e.message);
    }
}

async function simulatePayment(id, success) {
    const label = success
        ? 'Провести тестовую оплату?'
        : 'Сымитировать отклонение платежа?';

    if (!confirm(label + ' Это демонстрация, деньги не списываются.')) {
        return;
    }

    try {
        await api(`/api/invoices/${id}/payment`, {
            method: 'POST',
            body: JSON.stringify({ success })
        });

        await load();
    } catch (e) {
        alert(e.message);
    }
}

async function deleteInvoice(id) {
    if (!confirm('Удалить счёт? История платежей останется.')) return;

    try {
        await api('/api/invoices/' + id, {
            method: 'DELETE'
        });

        await load();
    } catch (e) {
        alert(e.message);
    }
}

load().catch(e => {
    alert('Не удалось загрузить заказы: ' + e.message);
});

ticker = setInterval(() => {
    if (orders.some(o => o.status === 'Активный')) {
        render();
    }
}, 1000);
