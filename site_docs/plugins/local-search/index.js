const {readFile} = require('node:fs/promises');
const path = require('node:path');

function searchableText(markdown) {
    return markdown
        .replace(/^---\r?\n[\s\S]*?\r?\n---\r?\n/, '')
        .replace(/^```.*$/gm, '')
        .replace(/^#{1,6} +/gm, '')
        .replace(/\[([^\]\n]+)\]\([^)]+\)/g, '$1')
        .replace(/`|\*\*/g, '')
        .replace(/\s+/g, ' ')
        .trim();
}

module.exports = function localSearch({siteDir}) {
    return {
        name: 'local-search',
        async allContentLoaded({allContent, actions}) {
            const {loadedVersions} = allContent['docusaurus-plugin-content-docs'].default;
            const pages = loadedVersions.flatMap(version => version.docs).filter(doc => !doc.draft && !doc.unlisted);
            const index = await Promise.all(pages.map(async ({source, title, permalink}) => {
                const filename = path.resolve(siteDir, source.replace(/^@site\//, ''));
                const text = searchableText(await readFile(filename, 'utf8'));
                return {title, permalink, text};
            }));
            await actions.createData('index.json', JSON.stringify(index));
        },
    };
};
