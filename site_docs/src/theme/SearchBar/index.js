import React, {useEffect, useRef, useState} from 'react';
import Link from '@docusaurus/Link';
import {search} from './search.mjs';
import styles from './styles.module.css';

function SearchIcon() {
    return (
        <svg aria-hidden="true" width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round">
            <circle cx="10" cy="10" r="7" />
            <path d="m15 15 6 6" />
        </svg>
    );
}

export default function SearchBar() {
    const trigger = useRef(null);
    const dialog = useRef(null);
    const input = useRef(null);
    const [shortcut, setShortcut] = useState('Ctrl K');
    const [pages, setPages] = useState(null);
    const [failed, setFailed] = useState(false);
    const [query, setQuery] = useState('');
    const results = search(pages ?? [], query);

    useEffect(() => {
        if (/Mac|iPhone|iPad/.test(navigator.platform)) setShortcut('⌘ K');
        function onShortcut(event) {
            if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k' && !event.altKey && !event.shiftKey) {
                event.preventDefault();
                if (dialog.current.open) input.current.select();
                else trigger.current.click();
            }
        }
        document.addEventListener('keydown', onShortcut);
        return () => document.removeEventListener('keydown', onShortcut);
    }, []);

    async function loadIndex() {
        setFailed(false);
        try {
            const index = await import('@generated/local-search/default/index.json');
            setPages(index.default);
        } catch {
            setFailed(true);
        }
    }

    function open() {
        dialog.current.showModal();
        input.current.focus();
        if (!pages) loadIndex();
    }

    function navigate(event) {
        if (event.nativeEvent.isComposing || !results.length || !['Enter', 'ArrowDown', 'ArrowUp'].includes(event.key)) return;
        const items = Array.from(dialog.current.querySelectorAll('input, a'));
        const index = items.indexOf(event.target);
        if (index === -1) return;
        if (event.key === 'Enter') {
            if (index !== 0) return;
            event.preventDefault();
            items[1].click();
            return;
        }
        event.preventDefault();
        const step = event.key === 'ArrowDown' ? 1 : -1;
        items[(index + step + items.length) % items.length].focus();
    }

    function status() {
        if (failed) return <>Couldn’t load search. <button type="button" onClick={loadIndex}>Try again</button></>;
        if (!pages) return 'Loading search…';
        if (!query.trim()) return 'Search by topic or API name.';
        if (!results.length) return 'No matches. Try a different term.';
        return `${results.length} ${results.length === 1 ? 'result' : 'results'}`;
    }

    return (
        <>
            <button ref={trigger} type="button" className={styles.trigger} aria-label="Search docs" aria-haspopup="dialog"
                    aria-keyshortcuts="Control+k Meta+k" onClick={open}>
                <SearchIcon />
                <span>Search docs</span>
                <kbd>{shortcut}</kbd>
            </button>
            <dialog ref={dialog} className={styles.dialog} aria-label="Search docs" onKeyDown={navigate}
                    onClose={() => setQuery('')} onClick={event => {
                        if (event.target === dialog.current) dialog.current.close();
                    }}>
                <div className={styles.field}>
                    <SearchIcon />
                    <input ref={input} aria-label="Search docs" placeholder="Search docs" autoComplete="off" spellCheck={false}
                           value={query} onChange={event => setQuery(event.target.value)} />
                    <button type="button" aria-label="Close search" onClick={() => dialog.current.close()}>×</button>
                </div>
                <div className={styles.status} role="status">{status()}</div>
                {results.length > 0 && (
                    <ul className={styles.results}>
                        {results.map(({title, permalink, excerpt}) => (
                            <li key={permalink}>
                                <Link to={permalink} autoAddBaseUrl={false} onClick={() => dialog.current.close()}>
                                    <strong>{title}</strong>
                                    <span>{excerpt}</span>
                                </Link>
                            </li>
                        ))}
                    </ul>
                )}
            </dialog>
        </>
    );
}
