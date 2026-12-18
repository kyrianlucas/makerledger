# MakerLedger web app (Angular)

The browser side of MakerLedger: log in, switch shops, import Etsy CSVs, manage products, materials and fee schedules.

## Run it

You need the API running first (see the main README). Then:

```powershell
cd client
npm install
npm start
```

Open http://localhost:4200 and log in with the demo user (its password is the `Seed:DemoUserPassword` you set in user-secrets).

`npm start` uses `proxy.conf.json`: the browser only ever talks to `localhost:4200`, and the dev server forwards
every `/api/...` call to the API at `http://localhost:5101` (both API launch profiles listen there). Because of that, the login cookie is "same-site"
and works with the API's strict cookie settings, and the API needs no CORS rules.

Run the API with its `http` profile (the default for `dotnet run`, as in the main README). The `https` profile
redirects http requests to `https://localhost:7278`, and the browser then refuses the dev certificate unless you
have trusted it with `dotnet dev-certs https --trust`.

## Tests

```powershell
npm test               # watch mode
npx ng test --watch=false
```

Unit tests use Vitest. They cover the logic most likely to break: error messages, the login redirect
(no open redirects), the auth guard and 401 handling, fee percent conversion and the CSV file checks.

## How it's organised

| Folder | What's in it |
| --- | --- |
| `src/app/core` | API calls, models, login state, shop switcher state, toasts, formatting |
| `src/app/layout` | The shell: top bar, navigation, shop switcher |
| `src/app/features` | One folder per page: auth, dashboard, import, products, materials, fees, shops |
| `src/app/shared` | Small pieces used by several pages |

Pages are standalone components using signals, loaded lazily per route.
