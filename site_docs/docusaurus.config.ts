import type {Config} from '@docusaurus/types';

const config: Config = {
    title: 'LaraSharp',
    url: 'https://larasharp.dev',
    baseUrl: '/',
    onBrokenLinks: 'throw',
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
        navbar: {title: 'LaraSharp'},
        prism: {additionalLanguages: ['csharp']},
    },
};

export default config;
