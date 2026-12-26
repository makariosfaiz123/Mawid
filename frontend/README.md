# Mawid web

The Next.js frontend of [Mawid](../README.md): Arabic first (right to left), English second.

## Run it

```bash
npm install
cp .env.example .env.local
npm run dev
```

Open <http://localhost:3000>. `NEXT_PUBLIC_API_BASE_URL` in `.env.local` says which API to use: a local one
(`docker compose up` in the repository root serves it on port 8080) or the deployed one,
`https://mawid-day0.runasp.net`. The deployed one accepts `http://localhost:3000` only until the repository variable
`WEB_ORIGIN` is set; after that it answers the live website alone, so use a local API.

## Commands

| Command | What it does |
|---|---|
| `npm run dev` / `build` / `start` | development server / production build / serve the build |
| `npm run lint`, `npm run typecheck`, `npm run format:check` | the checks CI runs |
| `npm test` | unit tests (Node's own test runner) |
| `npm run test:e2e` | browser tests; need a local API and site running (`E2E_API_URL`, `E2E_BASE_URL`, `E2E_BROWSER`) |
| `npm run api:generate` | regenerates `src/lib/api/schema.d.ts` from `docs/openapi.json` |

## Where things are

| Folder | Contents |
|---|---|
| `messages/` | every text of the interface, in Arabic and English |
| `src/app/[locale]/` | the pages |
| `src/features/` | what the pages are made of: `landing`, `street` (the drawn shops), `booking`, `manage`, `auth`, `owner`, `appointments` |
| `src/app/api/`, `src/lib/session/` | the owner's session: sign-in cookies and the calls passed on to the API |
| `src/components/ui/` | shadcn/ui components |
| `src/lib/api/` | generated types, the typed client, error codes and queries |
