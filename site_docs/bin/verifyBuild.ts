import {readFile, stat} from 'node:fs/promises';
import {join} from 'node:path';
import config from '../wrangler.json' with {type: 'json'};

const output = config.assets.directory;
for (const asset of ['index.html', '404.html', 'sitemap.xml', 'img/larasharp.svg', 'img/larasharp.png', 'img/larasharp-og.png']) {
    const path = join(output, asset);
    const file = await stat(path);
    if (!file.isFile() || !file.size) throw new Error(`Missing or empty build output: ${path}`);
}

const home = await readFile(join(output, 'index.html'), 'utf8');
if (!home.includes('LaraSharp') || !home.includes('rel="stylesheet"')) {
    throw new Error('Expected the LaraSharp documentation and stylesheet in the built home page.');
}
