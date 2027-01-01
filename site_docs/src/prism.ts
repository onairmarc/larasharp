import type {PrismTheme} from 'prism-react-renderer';

function visualStudioTheme(dark: boolean): PrismTheme {
    return {
        plain: {color: 'var(--ls-text)', backgroundColor: 'var(--ls-code)'},
        styles: [
            {
                types: ['comment', 'prolog', 'doctype', 'cdata'],
                style: {color: dark ? '#7fba72' : '#19732b'},
            },
            {
                types: ['keyword', 'boolean', 'builtin', 'tag', 'constant'],
                style: {color: dark ? '#69b5f5' : '#0000cc'},
            },
            {
                types: ['class-name', 'namespace', 'generic-method', 'type-expression', 'attr-name'],
                style: {color: dark ? '#4ec9b0' : '#006e70'},
            },
            {
                types: ['function', 'function-variable', 'constructor'],
                style: {color: dark ? '#dcdcaa' : '#74531f'},
            },
            {
                types: ['string', 'char', 'attr-value', 'regex', 'deleted'],
                style: {color: dark ? '#e39a80' : '#a31515'},
            },
            {
                types: ['number', 'inserted'],
                style: {color: dark ? '#b5cea8' : '#196728'},
            },
            {
                types: ['property', 'variable', 'parameter'],
                style: {color: dark ? '#9cdcfe' : '#045493'},
            },
            {
                types: ['directive', 'preprocessor', 'important', 'selector'],
                style: {color: dark ? '#c586c0' : '#85378a'},
            },
        ],
    };
}

export const lightTheme = visualStudioTheme(false);
export const darkTheme = visualStudioTheme(true);
