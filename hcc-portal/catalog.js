export function normalizeSearch(value) {
  return value
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .replace(/[đĐ]/g, 'd')
    .toLocaleLowerCase('vi')
    .replace(/[^\p{L}\p{N}]+/gu, ' ')
    .trim();
}

export function filterItems(catalog, query = '', group = 'all') {
  const terms = normalizeSearch(query).split(' ').filter(Boolean);
  const groups = new Map(catalog.groups.map((entry) => [entry.id, entry.name]));

  return catalog.items.filter((item) => {
    if (group !== 'all' && item.group !== group) return false;
    const searchable = normalizeSearch([item.name, groups.get(item.group), ...(item.keywords ?? [])].join(' '));
    return terms.every((term) => searchable.includes(term));
  });
}

export function validateCatalog(catalog) {
  if (!catalog || !Array.isArray(catalog.groups) || !Array.isArray(catalog.items)) {
    throw new Error('Catalog must contain groups and items.');
  }
  const groupIds = new Set(catalog.groups.map((group) => group.id));
  if (groupIds.size !== catalog.groups.length) throw new Error('Duplicate group ID.');
  const ids = new Set();
  const urls = new Set();
  for (const item of catalog.items) {
    if (!item.id || ids.has(item.id)) throw new Error('Missing or duplicate item ID.');
    if (typeof item.name !== 'string' || !item.name.trim()) throw new Error('Missing procedure name.');
    if (!groupIds.has(item.group)) throw new Error('Unknown procedure group.');
    if (item.keywords && (!Array.isArray(item.keywords) || item.keywords.some((word) => typeof word !== 'string'))) {
      throw new Error('Search keywords must be strings.');
    }
    const url = new URL(item.url);
    if (url.protocol !== 'https:' || url.hostname !== 'dichvucong.gov.vn' || url.username || url.password) {
      throw new Error('Procedure must link to the supplied public-service portal.');
    }
    if (!url.searchParams.get('formalityId') || !url.searchParams.get('formalityCaseId')) {
      throw new Error('Missing procedure or case ID.');
    }
    if (urls.has(item.url)) throw new Error('Duplicate procedure URL.');
    ids.add(item.id);
    urls.add(item.url);
  }
  return catalog;
}
