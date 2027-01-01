import config from '../wrangler.json' with {type: 'json'};

const hostsPerRequest = 100;

function required(env: NodeJS.ProcessEnv, name: string): string {
    const value = env[name]?.trim();
    if (!value) throw new Error(`Missing ${name}.`);
    return value;
}

export async function purgeWorkerDomains(env: NodeJS.ProcessEnv, request: typeof fetch = fetch) {
    const account = required(env, 'CLOUDFLARE_ACCOUNT_ID');
    const token = env.CLOUDFLARE_API_TOKEN?.trim();
    const headers: Record<string, string> = token
        ? {Authorization: `Bearer ${token}`}
        : {'X-Auth-Email': required(env, 'CLOUDFLARE_EMAIL'), 'X-Auth-Key': required(env, 'CLOUDFLARE_API_KEY')};

    async function call(path: string, hosts?: string[]): Promise<unknown> {
        const response = await request(`https://api.cloudflare.com/client/v4${path}`, {
            method: hosts ? 'POST' : 'GET',
            headers: {...headers, 'Content-Type': 'application/json'},
            body: hosts ? JSON.stringify({hosts}) : undefined,
        });
        if (!response.ok) throw new Error(`Cloudflare ${path} returned HTTP ${response.status}.`);

        // Cloudflare can reject a purge with HTTP 200.
        const body = await response.json();
        if (body?.success !== true) throw new Error(`Cloudflare rejected ${path}: ${JSON.stringify(body?.errors)}`);
        return body.result;
    }

    const domains = await call(`/accounts/${account}/workers/domains`);
    if (!Array.isArray(domains)) throw new Error('Expected a list of Worker domains from Cloudflare.');

    const zones = new Map<string, string[]>();
    for (const domain of domains) {
        if (domain.service !== config.name) continue;
        const {zone_id: zone, hostname} = domain;
        if (typeof zone !== 'string' || !zone || typeof hostname !== 'string' || !hostname) {
            throw new Error(`Invalid custom domain for ${config.name}.`);
        }
        const hosts = zones.get(zone) ?? [];
        hosts.push(hostname);
        zones.set(zone, hosts);
    }

    if (!zones.size) console.warn(`No custom domains attached to ${config.name}. Skipping cache purge.`);
    for (const [zone, hosts] of zones) {
        for (let i = 0; i < hosts.length; i += hostsPerRequest) {
            await call(`/zones/${zone}/purge_cache`, hosts.slice(i, i + hostsPerRequest));
        }
        console.log(`Purged ${hosts.length} hostname(s) for ${config.name}.`);
    }
}

if (import.meta.main) await purgeWorkerDomains(process.env);
