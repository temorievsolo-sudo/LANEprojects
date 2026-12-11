
let orders = [], categories = [];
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
    const response = await fetch(url, {
        headers: { 'Content-Type': 'application/json' },
        ...opts
    });

    const text = await response.text();

    if (!response.ok) {
        let message = text;

        try {
            message = JSON.parse(text);
        } catch {}

        throw new Error(
            typeof message === 'string'
                ? message
                : JSON.stringify(message)
        );
    }

    if (!text.trim()) return null;

    try {
        return JSON.parse(text);
    } catch {
        return null;
    }
}

const money = n => Number(n || 0).toLocaleString('ru-RU', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2
}) + ' ₽';

const date = s => s
    ? new Date(s).toLocaleString('ru-RU')
    : '—';

async function load() {
    const [ordersData, categoriesData] = await Promise.all([
        api('/api/orders'),
        api('/api/categories')
    ]);

    orders = Array.isArray(ordersData) ? ordersData : [];
    categories = Array.isArray(categoriesData) ? categoriesData : [];

    render();
    fillCategories();
}

function showPage(name) {
    currentPage = name;

    document.querySelectorAll('.page').forEach(page => {
        page.classList.add('hidden');
    });

    const page = $('page-' + name);

    if (page) {
        page.classList.remove('hidden');
    }

    document.querySelectorAll('.nav').forEach(button => {
        button.classList.toggle(
            'active',
            button.dataset.page === name
        );
    });

    render();
}

function toggleMenu() {
    $('userMenu').classList.toggle('hidden');
}

function closeModal(id) {
    $(id).classList.add('hidden');
}

function fillCategories() {
    $('category').innerHTML =
        '<option value="">Без категории</option>' +
        categories.map(category => `
            <option value="${esc(category)}">
                ${esc(category)}
            </option>
        `).join('');
}

function formatTime(seconds) {
    seconds = Math.max(0, seconds || 0);

    const hours = Math.floor(seconds / 3600);
    const minutes = Math.floor(seconds % 3600 / 60);
    const secs = seconds % 60;

    return [hours, minutes, secs]
        .map(value => String(value).padStart(2, '0'))
        .join(':');
}

function elapsed(order) {
    return (order.elapsedSeconds || 0) +
        (order.startedAt
            ? Math.max(
                0,
                Math.floor(
                    (Date.now() - new Date(order.startedAt).getTime()) / 1000
                )
            )
            : 0);
}

function orderRow(order) {
    return `
        <div class="order-row">
            <div class="order-main">
                <div class="order-title">
                    ${esc(order.title)}
                </div>

                <div class="order-meta">
                    ${esc(order.customer)} ·
                    ${esc(order.category || 'Без категории')} ·
                    срок: ${esc(order.deadline || 'не указан')}
                </div>
            </div>

            <div class="order-price">
                ${money(order.price)}
            </div>

            <div class="status">
                ${esc(order.status)}
            </div>

            ${order.status === 'Активный'
                ? `<div class="time">${formatTime(elapsed(order))}</div>`
                : ''
            }

            <div class="actions">
                <button class="small" onclick="details('${order.id}')">
                    Открыть
                </button>
            </div>
        </div>
    `;
}

function renderList(id, list) {
    $(id).innerHTML = list.length
        ? list.map(orderRow).join('')
        : '<div class="empty">Пока здесь ничего нет.</div>';
}

function render() {
    const filteredOrders = orders.filter(order =>
        order.status === 'Новый' &&
        (
            selectedCategory === 'Все' ||
            order.category === selectedCategory
        )
    );

    renderList('ordersList', filteredOrders);

    renderList(
        'activeList',
        orders.filter(order => order.status === 'Активный')
    );

    renderList(
        'doneList',
        orders.filter(order => order.status === 'Завершённый')
    );

    $('manageList').innerHTML = orders.length
        ? orders.map(orderRow).join('')
        : '<div class="empty">Заказов пока нет.</div>';

    renderCategories();
    renderCategoryFilters();
}

function renderCategoryFilters() {
    const names = ['Все', ...categories];

    $('categoryFilters').innerHTML = names.map(name => `
        <button
            class="category-filter ${selectedCategory === name ? 'selected' : ''}"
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
    $('categoriesList').innerHTML = categories.length
        ? categories.map(category => `
            <div class="category-row">
                <span>${esc(category)}</span>

                <button
                    class="small"
                    onclick="deleteCategory('${encodeURIComponent(category)}')">
                    Удалить
                </button>
            </div>
        `).join('')
        : '<div class="empty">Категорий пока нет. Добавьте первую категорию выше.</div>';
}

function openOrder(order = null) {
    $('orderModalTitle').textContent =
        order ? 'Редактировать заказ' : 'Новый заказ';

    $('orderId').value = order?.id || '';
    $('customer').value = order?.customer || '';
    $('title').value = order?.title || '';
    $('category').value = order?.category || '';
    $('price').value = order?.price ?? '';
    $('deadline').value = order?.deadline || '';
    $('description').value = order?.description || '';

    $('orderModal').classList.remove('hidden');
}

async function saveOrder(event) {
    event.preventDefault();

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

        await api(
            id ? '/api/orders/' + id : '/api/orders',
            {
                method: id ? 'PUT' : 'POST',
                body: JSON.stringify(data)
            }
        );

        closeModal('orderModal');
        await load();

    } catch (error) {
        alert('Не удалось сохранить заказ: ' + error.message);
    }
}

function details(id) {
    const order = orders.find(item => item.id === id);

    if (!order) return;

    const history = order.history || [{
        status: order.status,
        at: order.createdAt,
        note: 'Заказ создан'
    }];

    $('detailContent').innerHTML = `
        <div class="detail-hero">
            <div class="eyebrow">
                ЗАКАЗ #${esc(order.id.slice(0, 8).toUpperCase())}
            </div>

            <h2>${esc(order.title)}</h2>

            <span class="detail-status">
                ${esc(order.status)}
            </span>
        </div>

        <div class="detail-grid">
            <div class="detail-line">
                <div class="detail-label">ЗАКАЗЧИК</div>
                <b>${esc(order.customer)}</b>
            </div>

            <div class="detail-line">
                <div class="detail-label">КАТЕГОРИЯ</div>
                ${esc(order.category || 'Без категории')}
            </div>

            <div class="detail-line">
                <div class="detail-label">СТОИМОСТЬ</div>
                <b>${money(order.price)}</b>
            </div>

            <div class="detail-line">
                <div class="detail-label">СРОК ВЫПОЛНЕНИЯ</div>
                ${esc(order.deadline || 'Не указан')}
            </div>

            <div class="detail-line">
                <div class="detail-label">ДАТА СОЗДАНИЯ</div>
                ${date(order.createdAt)}
            </div>

            ${order.status === 'Активный' ? `
                <div class="detail-line">
                    <div class="detail-label">ВРЕМЯ В РАБОТЕ</div>
                    <b class="time">${formatTime(elapsed(order))}</b>
                </div>
            ` : ''}
        </div>

        <div class="detail-description">
            <div class="detail-label">ОПИСАНИЕ ЗАДАЧИ</div>
            <p>
                ${esc(order.description || 'Заказчик не добавил описание.')}
            </p>
        </div>

        <div class="section-caption">
            История заказа
        </div>

        <div class="timeline">
            ${history.slice().reverse().map(item => `
                <div class="timeline-item">
                    <b>${esc(item.status)}</b>
                    <span>${date(item.at)}</span>
                    <small>${esc(item.note || '')}</small>
                </div>
            `).join('')}
        </div>

        <div class="detail-actions">
            ${order.status === 'Новый' ? `
                <button class="primary"
                    onclick="setStatus('${id}', 'Активный')">
                    Взять в работу
                </button>

                <button class="small"
                    onclick="setStatus('${id}', 'Отклонённый')">
                    Отклонить
                </button>
            ` : ''}

            ${order.status === 'Активный' ? `
                <button class="primary"
                    onclick="setStatus('${id}', 'Завершённый')">
                    Завершить заказ
                </button>
            ` : ''}

            ${order.status === 'Отклонённый' ||
              order.status === 'Завершённый' ? `
                <button class="small"
                    onclick="setStatus('${id}', 'Новый')">
                    Вернуть в новые
                </button>
            ` : ''}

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
    const order = orders.find(item => item.id === id);

    closeModal('detailModal');
    openOrder(order);
}

async function setStatus(id, status) {
    try {
        await api(`/api/orders/${id}/status`, {
            method: 'POST',
            body: JSON.stringify({ status })
        });

        closeModal('detailModal');
        await load();
        details(id);

    } catch (error) {
        alert('Не удалось изменить статус заказа: ' + error.message);
    }
}

async function removeOrder(id) {
    if (!confirm('Удалить заказ?')) return;

    try {
        await api('/api/orders/' + id, {
            method: 'DELETE'
        });

        closeModal('detailModal');
        await load();

    } catch (error) {
        alert('Не удалось удалить заказ: ' + error.message);
    }
}

async function addCategory(event) {
    event.preventDefault();

    try {
        await api('/api/categories', {
            method: 'POST',
            body: JSON.stringify({
                name: $('categoryName').value
            })
        });

        $('categoryName').value = '';

        await load();

    } catch (error) {
        alert(error.message);
    }
}

async function deleteCategory(name) {
    try {
        await api('/api/categories/' + name, {
            method: 'DELETE'
        });

        if (selectedCategory === decodeURIComponent(name)) {
            selectedCategory = 'Все';
        }

        await load();

    } catch (error) {
        alert('Не удалось удалить категорию: ' + error.message);
    }
}

load().catch(error => {
    alert('Не удалось загрузить данные: ' + error.message);
});

ticker = setInterval(() => {
    if (orders.some(order => order.status === 'Активный')) {
        render();
    }
}, 1000);
