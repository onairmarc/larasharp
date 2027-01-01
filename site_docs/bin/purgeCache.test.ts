import assert from 'node:assert/strict';
import {test} from 'node:test';
import config from '../wrangler.json' with {type: 'json'};
import {purgeWorkerDomains} from './purgeCache.ts';

const env = {CLOUDFLARE_ACCOUNT_ID: 'account', CLOUDFLARE_API_TOKEN: 'token'};
const domain = {service: config.name, zone_id: 'zone', hostname: 'docs.example.com'};
const success = (result: unknown) => Response.json({success: true, result});

test('purges only the selected Worker, grouped by zone in batches of 100', async () => {
    const hosts = Array.from({length: 101}, (_, i) => `docs${i}.example.com`);
    const sent: unknown[] = [];
    await purgeWorkerDomains(env, async (url, init) => {
        assert.equal(new Headers(init?.headers).get('Authorization'), 'Bearer token');
        if (init?.method === 'GET') {
            assert.equal(url, 'https://api.cloudflare.com/client/v4/accounts/account/workers/domains');
            return success([
                ...hosts.map(hostname => ({...domain, hostname})),
                {...domain, service: 'another-worker'},
                {...domain, zone_id: 'second', hostname: 'example.org'},
            ]);
        }
        assert.equal(init?.method, 'POST');
        sent.push([url, JSON.parse(String(init.body))]);
        return success({});
    });
    assert.deepEqual(sent, [
        ['https://api.cloudflare.com/client/v4/zones/zone/purge_cache', {hosts: hosts.slice(0, 100)}],
        ['https://api.cloudflare.com/client/v4/zones/zone/purge_cache', {hosts: hosts.slice(100)}],
        ['https://api.cloudflare.com/client/v4/zones/second/purge_cache', {hosts: ['example.org']}],
    ]);
});

test('supports email and key authentication before the first domain is attached', async () => {
    await purgeWorkerDomains({CLOUDFLARE_ACCOUNT_ID: 'account', CLOUDFLARE_EMAIL: 'ops@example.com', CLOUDFLARE_API_KEY: 'key'}, async (_, init) => {
        assert.equal(init?.method, 'GET');
        const headers = new Headers(init.headers);
        assert.equal(headers.get('X-Auth-Email'), 'ops@example.com');
        assert.equal(headers.get('X-Auth-Key'), 'key');
        return success([]);
    });
});

test('fails on missing credentials, malformed results, HTTP errors, or rejected purges', async () => {
    await assert.rejects(purgeWorkerDomains({}), /CLOUDFLARE_ACCOUNT_ID/);
    await assert.rejects(purgeWorkerDomains(env, async () => success(null)), /list of Worker domains/);
    await assert.rejects(purgeWorkerDomains(env, async () => new Response(null, {status: 403})), /HTTP 403/);
    await assert.rejects(purgeWorkerDomains(env, async (_, init) => init?.method === 'GET'
        ? success([domain])
        : Response.json({success: false, errors: [{message: 'Purge denied'}]})), /Purge denied/);
});
