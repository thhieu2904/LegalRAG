import { filterItems, validateCatalog } from './catalog.js';
import { iconNodes } from './icons.js';

function icon(name) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  svg.setAttribute('viewBox', '0 0 24 24');
  svg.setAttribute('fill', 'none');
  svg.setAttribute('stroke', 'currentColor');
  svg.setAttribute('stroke-width', '1.8');
  svg.setAttribute('stroke-linecap', 'round');
  svg.setAttribute('stroke-linejoin', 'round');
  svg.setAttribute('aria-hidden', 'true');
  for (const [tag, attributes] of iconNodes[name] ?? iconNodes['file-text']) {
    const part = document.createElementNS('http://www.w3.org/2000/svg', tag);
    for (const [attribute, value] of Object.entries(attributes)) part.setAttribute(attribute, String(value));
    svg.append(part);
  }
  return svg;
}

function node(tag, className, text) {
  const element = document.createElement(tag);
  if (className) element.className = className;
  if (text !== undefined) element.textContent = text;
  return element;
}

for (const placeholder of document.querySelectorAll('[data-icon]')) {
  placeholder.append(icon(placeholder.dataset.icon));
}

const search = document.querySelector('#search');
const clearButton = document.querySelector('#clear-search');
const filterContainer = document.querySelector('#filters');
const catalogContainer = document.querySelector('#catalog');
const resultCount = document.querySelector('#result-count');
const emptyState = document.querySelector('#empty-state');
const state = { group: 'all', catalog: null };
const groupIcons = { all: 'grid', civil: 'users', certification: 'badge', business: 'store', land: 'map' };

function renderFilters() {
  const groups = [{ id: 'all', name: 'Tất cả' }, ...state.catalog.groups];
  for (const group of groups) {
    const button = node('button', 'filter-button');
    button.type = 'button';
    button.dataset.group = group.id;
    button.setAttribute('aria-pressed', String(state.group === group.id));
    button.setAttribute('aria-controls', 'catalog');
    const count = group.id === 'all' ? state.catalog.items.length : state.catalog.items.filter((item) => item.group === group.id).length;
    const label = node('span', 'filter-label');
    label.append(icon(groupIcons[group.id]), node('span', '', group.name));
    button.append(label, node('span', 'filter-count', String(count)));
    button.addEventListener('click', () => {
      state.group = group.id;
      render();
    });
    filterContainer.append(button);
  }
}

function renderCard(item) {
  const card = node('a', 'service-card');
  card.href = item.url;
  card.target = '_blank';
  card.rel = 'noopener noreferrer';
  card.dataset.itemId = item.id;
  card.setAttribute('aria-label', `${item.name} — Xem thủ tục trên Cổng Dịch vụ công, mở trong tab mới`);

  const cardIcon = node('span', 'card-icon');
  cardIcon.dataset.tone = item.tone;
  cardIcon.append(icon(item.icon));
  const copy = node('div', 'card-copy');
  const category = state.catalog.groups.find((group) => group.id === item.group).name;
  copy.append(node('h3', 'card-title', item.name), node('span', 'card-category', category));
  const action = node('span', 'card-action');
  action.append(icon('arrow-up-right'));
  card.append(cardIcon, copy, action);
  return card;
}

function render() {
  const items = filterItems(state.catalog, search.value, state.group);
  catalogContainer.replaceChildren();
  clearButton.hidden = search.value.length === 0;
  emptyState.hidden = items.length > 0;
  resultCount.textContent = items.length === state.catalog.items.length
    ? `${items.length} thủ tục`
    : `${items.length} / ${state.catalog.items.length} thủ tục`;
  document.querySelector('#procedures-heading').textContent = search.value.trim()
    ? 'Kết quả tìm kiếm'
    : state.group === 'all'
      ? 'Tất cả thủ tục'
      : state.catalog.groups.find((group) => group.id === state.group).name;

  for (const button of filterContainer.querySelectorAll('button')) {
    button.setAttribute('aria-pressed', String(button.dataset.group === state.group));
  }

  if (items.length) {
    const section = node('section');
    section.setAttribute('aria-labelledby', 'procedures-heading');
    const grid = node('div', 'card-grid');
    grid.append(...items.map(renderCard));
    section.append(grid);
    catalogContainer.append(section);
  }
}

try {
  const response = await fetch(new URL('./data/catalog.json', import.meta.url));
  if (!response.ok) throw new Error(`Catalog request failed: ${response.status}`);
  state.catalog = validateCatalog(await response.json());
  search.value = new URLSearchParams(location.search).get('q') ?? '';
  renderFilters();
  render();
  search.addEventListener('input', render);
  document.querySelector('#search-form').addEventListener('submit', (event) => {
    event.preventDefault();
    render();
  });
  clearButton.addEventListener('click', () => {
    search.value = '';
    render();
    search.focus();
  });
  document.querySelector('#reset-search').addEventListener('click', () => {
    search.value = '';
    state.group = 'all';
    render();
    search.focus();
  });
} catch (error) {
  document.querySelector('#load-error').hidden = false;
  resultCount.textContent = 'Danh mục chưa tải được';
  console.error('Unable to load procedure catalog.', error);
} finally {
  catalogContainer.setAttribute('aria-busy', 'false');
}
