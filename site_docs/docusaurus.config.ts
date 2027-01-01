import type {Config} from '@docusaurus/types';
import {darkTheme, lightTheme} from './src/prism.ts';

const config: Config = {
    title: 'LaraSharp',
    favicon: 'img/larasharp.png',
    url: 'https://larasharp.dev',
    baseUrl: '/',
    onBrokenLinks: 'throw',
    plugins: ['./plugins/local-search/index.js'],
    presets: [
        [
            'classic',
            {
                docs: {
                    path: '../docs/public',
                    sidebarPath: './sidebars.json',
                    routeBasePath: '/',
                },
                blog: false,
                theme: {customCss: './src/css/custom.css'},
            },
        ],
    ],
    themeConfig: {
        colorMode: {respectPrefersColorScheme: true},
        navbar: {
            title: 'LaraSharp',
            logo: {alt: '', src: 'img/larasharp.svg'},
            items: [
                {to: '/', label: 'Documentation', position: 'left', className: 'docs-home'},
                {type: 'search', position: 'right'},
                {href: 'https://github.com/onairmarc/larasharp', label: 'GitHub', position: 'right'},
            ],
        },
        prism: {theme: lightTheme, darkTheme, additionalLanguages: ['csharp']},
    },
};

export default config;
