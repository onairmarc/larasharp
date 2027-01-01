/// <reference types="@docusaurus/theme-classic" />

import React, {useEffect, useState} from 'react';
import {useCodeBlockContext} from '@docusaurus/theme-common/internal';
import Button from '@theme/CodeBlock/Buttons/Button';
import WordWrapButton from '@theme/CodeBlock/Buttons/WordWrapButton';
import Container from '@theme/CodeBlock/Container';
import Content from '@theme/CodeBlock/Content';
import type {Props} from '@theme/CodeBlock/Layout';
import IconCopy from '@theme/Icon/Copy';
import IconSuccess from '@theme/Icon/Success';

const languageNames = new Map([
    ['csharp', 'C#'],
    ['cs', 'C#'],
    ['bash', 'Bash'],
    ['shell', 'Shell'],
    ['sh', 'Shell'],
    ['js', 'JavaScript'],
    ['javascript', 'JavaScript'],
    ['json', 'JSON'],
    ['plaintext', 'Text'],
    ['text', 'Text'],
]);

function CopyButton({code}: {code: string}) {
    const [status, setStatus] = useState<'Copy' | 'Copying' | 'Copied' | 'Copy failed'>('Copy');

    useEffect(() => {
        if (status !== 'Copied' && status !== 'Copy failed') return;
        const timeout = window.setTimeout(() => setStatus('Copy'), status === 'Copied' ? 2000 : 5000);
        return () => window.clearTimeout(timeout);
    }, [status]);

    async function copy() {
        if (status === 'Copying') return;
        setStatus('Copying');
        try {
            await navigator.clipboard.writeText(code);
            setStatus('Copied');
        } catch {
            setStatus('Copy failed');
        }
    }

    const Icon = status === 'Copied' ? IconSuccess : IconCopy;
    return (
        <Button className="ls-code-copy" onClick={copy} aria-disabled={status === 'Copying'}
            aria-label={status === 'Copy' ? 'Copy code to clipboard' : status}>
            <Icon aria-hidden="true" />
            <span aria-live="polite" aria-atomic="true">{status}</span>
        </Button>
    );
}

export default function CodeBlockLayout({className}: Props) {
    const {metadata: {code, language, title, className: codeClass}} = useCodeBlockContext();
    return (
        <Container as="div" className={`ls-code-block ${codeClass} ${className ?? ''}`}>
            <div className="ls-code-header">
                <div className="ls-code-description">
                    <span className="ls-code-language">{languageNames.get(language) ?? (language || 'Text')}</span>
                    {title && <span className="ls-code-title">{title}</span>}
                </div>
                <div className="ls-code-actions">
                    <WordWrapButton />
                    <CopyButton code={code} />
                </div>
            </div>
            <Content className="ls-code-content" />
        </Container>
    );
}
