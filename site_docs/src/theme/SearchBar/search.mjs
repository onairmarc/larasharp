export function search(pages, query) {
    const phrase = query.trim().toLowerCase();
    if (!phrase) return [];

    const terms = phrase.split(/\s+/);
    const results = [];
    for (const {title, permalink, text} of pages) {
        const heading = title.toLowerCase();
        const body = text.toLowerCase();
        if (!terms.every(term => heading.includes(term) || body.includes(term))) continue;

        const phraseIndex = body.indexOf(phrase);
        const match = phraseIndex >= 0 ? phraseIndex : body.indexOf(terms.find(term => !heading.includes(term)) ?? terms[0]);
        const start = Math.max(0, match - 50);
        const end = start + 170;
        const excerpt = (start ? '…' : '') + text.slice(start, end) + (end < text.length ? '…' : '');
        const score = heading === phrase ? 4 : heading.includes(phrase) ? 3 : phraseIndex >= 0 ? 2 : 1;
        results.push({title, permalink, excerpt, score});
    }
    return results.sort((a, b) => b.score - a.score || a.title.localeCompare(b.title));
}
