# LaraSharp documentation site

Docusaurus builds [the public guides](../docs/public/) into `build/`. The [Cloudflare Worker](wrangler.json) serves those files directly.
Use Node.js 24 and the Bun version in [package.json](package.json). Run the following commands from `site_docs/`:

| Command | Purpose |
| --- | --- |
| `bun install --frozen-lockfile` | Install the locked dependencies, including Wrangler. |
| `bun run start` | Preview changes with Docusaurus. |
| `bun run test` | Test cache purging with simulated Cloudflare responses. |
| `bun run build` | Typecheck, build the site, check links, and verify the output. |
| `bun run cf:dev` | Build and preview the site with Wrangler's local Workers runtime. |
| `bun run deploy` | Build and publish from a workstation with Cloudflare credentials. |
| `bun run cf:purge` | Purge the custom domains attached to this Worker. |

## Configure GitHub Actions

Create a GitHub environment named `cloudflare`. Restrict deployments to trusted branches and add these environment secrets:

- `CLOUDFLARE_ACCOUNT_ID`: The account that owns the Worker.
- `CLOUDFLARE_API_TOKEN`: A scoped token with Workers Scripts Write on that account and Cache Purge for each zone served by the Worker.

For accounts using a Global API Key, set `CLOUDFLARE_EMAIL` and `CLOUDFLARE_API_KEY` in place of the token. Use one authentication method.
The workflow passes credentials only to the publish and purge steps.

## Deploy

Once the [workflow](../.github/workflows/deploy-docs.yml) is on the default branch, open **Actions → Deploy documentation to Cloudflare Workers → Run workflow**.
Select the trusted ref to publish. Pushes and tags never trigger this workflow automatically.

The workflow tests and builds once, then runs Wrangler under Node.js against the verified output. A separate job purges the Worker's custom domains by hostname.
If the purge fails, rerun the failed job to retry it without uploading the site again.

On the first run, check the `workers.dev` URL in Wrangler's output. A warning about missing custom domains is expected. To serve the site at its configured
canonical URL, open **Workers & Pages → larasharp-docs → Settings → Domains & Routes → Add → Custom Domain** and attach `larasharp.dev`.
The workflow leaves DNS and domain bindings under dashboard control.

## Tooling licenses

Wrangler is a development dependency. Its local runtime uses Sharp and libvips (LGPL-3.0-or-later). The maintainer approved libvips for this project's
development and CI tooling. Record that approval in the pull request. The deployment uploads only the generated site.
