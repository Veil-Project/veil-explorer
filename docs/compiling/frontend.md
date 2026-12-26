# Frontend building
[NodeJS 20 and npm](https://nodejs.org/en/) required to build frontend.

## Setup

Make sure to install the dependencies

```bash
npm install
```

## Upgrade nuxt3 to latest version
```bash
npx nuxi upgrade
```

## Check typings

```bash
npx nuxi typecheck
```

## Tests

Run the frontend unit tests:

```bash
npm test
```

Collect frontend TypeScript coverage:

```bash
npm run test:coverage
```

Run Playwright end-to-end tests against a running local app:

```bash
npx playwright install chromium
npm run test:e2e
```

Set `PLAYWRIGHT_BASE_URL` to test a different app URL.

## Development

Start the development server on http://localhost:3000

```bash
npm run dev
```

## Production

Build the application for production:

```bash
npm run build
```