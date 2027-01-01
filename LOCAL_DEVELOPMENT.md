# Coast & Carry · Local development

[Project overview](README.md) · [M3A verification](M3A-BOOKINGS.md) · [M3B customer bookings](M3B-BOOKINGS.md)

M3B uses the same port (5188), settings, database and accounts as v2.0.0. Read the [upgrade notes](M3A-BOOKINGS.md#upgrading-from-v200) if you already have that demo. The first normal launch adds booking storage and preserves the existing accounts and quotes. The M1.1 demo uses a separate database and port 5187.

## Check the connection before first setup

Extract this complete folder separately from any older build. In the folder with `CoastCarry.slnx`, run `.\Diagnose.cmd` in PowerShell. It restores and builds the code, then runs a read-only query against the local PostgreSQL server using the same driver as the app. It checks for a settings file without reading its contents. It creates no database, roles, schema or saved passwords. This check does not test permissions to create a database or role.

Type the local PostgreSQL `postgres` password at the hidden prompt and press Enter. The check closes after printing the result. Keep credentials, settings and the mover invitation private.

- **CHECK PASSED** means the administrator login succeeded and the database, role and settings file are absent. Run `.\Start.cmd` and enter the same password when prompted. Open [the health check](http://127.0.0.1:5188/health) while the terminal is running. Look for `{"status":"ready","database":"PostgreSQL"}`.
- **Existing items** means this is not a clean first setup. If setup previously failed, review the local state before proceeding. Never delete existing items to force a retry.
- **STEP / ERROR / TYPE** indicate where setup stopped. These three lines are designed to be shared without passwords or invitations. The app does not print SQL or raw driver messages. Password input is hidden even when typed correctly.
- On macOS or Linux, use `dotnet run --no-launch-profile --project src/CoastCarry.Api -- --diagnose` from the project root.

## First run on Windows

You need the .NET 10 SDK, a running local PostgreSQL server and internet access for the initial NuGet restore. Use your normal Windows account. A Node installation and Docker are unnecessary.

1. Extract the ZIP into a fresh folder outside any other project. Open the folder containing **Start.cmd**. In File Explorer you can type `pwsh` in the address bar and press Enter to open PowerShell there.
2. If you use the usual PostgreSQL port 5432, run the command below. If yours differs, use the port example further down before first setup.
3. At the hidden password prompt enter the password of the **local postgres database administrator**. No characters will appear as you type. Enter it only at this prompt, never in chat, screenshots, command arguments or source files.
4. Keep the terminal open and private. Visit [the local app](http://127.0.0.1:5188/). Select **Create an account** to register a customer with a fictional name, email and unique 12–128 character password. Use sample data only. The local demo has no email verification or password reset process.

```powershell
.\Start.cmd
```

**What first setup changes.** It checks the server at 127.0.0.1 for existing names, then creates the role `coast_carry_m2_app` and the database `coast_carry_m2_dev`. It installs the account, quote and booking tables in that database. It stops on a name collision, and contains no reset or deletion of an existing development database. The app role owns this development database and has no superuser, role-creation or database-creation privileges. Your PostgreSQL instance may still grant default PUBLIC privileges elsewhere. For a completely separate server, point first setup at a dedicated local PostgreSQL instance.

The administrator password is used in memory during setup. A separate random app password and the selected database port are saved as **plain text** in the current user's `%LOCALAPPDATA%\CoastCarry\local-m2.json`. Protect this file, keep it out of Git and avoid sharing its contents. Subsequent runs reuse it. Stopping the app with Ctrl+C keeps accounts, quotes and booking requests, and expires all sign-ins. An unused invitation is replaced on restart. Unsaved draft fields are held only in page memory.

For a non-default PostgreSQL port, change the example value to match your local installation before running setup.

```powershell
$env:COAST_PG_PORT = '5433'
.\Start.cmd
```

## Try both sides in two tabs

Sign in with the same email and password after a restart. The API chooses the role from the account. The first mover enrolment uses the invitation shown in the startup terminal. Once there is a mover, the invitation link disappears and future runs use the existing account. This app models a single moving company. No one needs the database administrator password to use an existing account.

| Action | Expected result |
| --- | --- |
| A customer chooses **Try a sample move**, then continues through inventory, contact and review. | Berea to Melville, one sofa, four boxes, three flights at collection and ground floor at delivery. |
| Select **Request quote** and **Open mover tab**. Use **I have a mover invitation** and set up the desk with a different email, password and current invitation. On later visits sign in. | A new request appears in **Mover desk**. |
| Open the request. | Route R2 800 + inventory R440 + stairs R450 = **R3 690**. The suggested price stays on the mover side. |
| Enter **3800** and a note about wrapping the sofa. Choose **Offer price**. | The request changes to Quoted. |
| Return to the first tab. Choose **View my request** or **Refresh status**. Accept and confirm. | Both views show **R3 800** and Accepted after refresh. |
| On an accepted sample quote, select **Book my move**, choose an open time, then **Request booking** and **Send request**. | A separate BK reference appears in **My bookings** as Pending. The same quote now offers **View booking**. |
| Open a fresh tab and create a second customer account. | The first customer’s move is absent from **My quotes**. |
| Copy the first customer’s quote URL and paste it into the address bar of the second customer’s tab. | The page says **Request unavailable** and displays no details of the first customer’s move. |

To repeat the [Windows restart test](M2-CHECKS.md#windows-walkthrough), leave both accounts signed in. Stop the app with Ctrl+C and restart it with `.\Start.cmd`. Refresh both tabs. Each person should have to sign in again. Check the reference, price and status in both workspaces. The mover can use the existing account without another invitation.

Select your name in the header to sign out. Open a fresh tab for each account. Duplicating a tab can copy its session selector, so use **Open mover tab** or a new tab. Signing out clears the tab immediately and asks the server to revoke that session. If the request cannot reach the server, restarting the demo ends all remaining sessions. Closing a tab does not explicitly sign you out. The server expires sessions after eight hours or on restart. Use separate browser profiles on a shared machine.

## Running the checks

After first setup, Ctrl+C stops the running app. From the same folder run the following.

```powershell
.\Start.cmd check
```

The checks request the local postgres password to create a uniquely named `coast_carry_check_…` database owned by the app role. The check runner starts the API on temporary loopback ports and exercises the endpoints against real PostgreSQL. It drops only that generated test database in a finally block. It leaves the development records alone. Let it finish before closing the terminal. The expected final line is **126 checks passed.** See [the verification record](M3B-BOOKINGS.md#verification).

For Linux, macOS or a manual launch, run these commands from the extracted project root. The first two start the app. Use the last one separately to run the checks.

```sh
dotnet restore CoastCarry.slnx --locked-mode
dotnet run --no-restore --project src/CoastCarry.Api
dotnet run --no-restore --project tests/CoastCarry.Checks
```

## Browser regressions

These 16 checks use Playwright and Chromium. The normal demo and `Start.cmd check` work without Node.js. For the browser suite, use Node.js 22 or 24 with npm. After the first database setup, run these commands from the project root. The first two install test tools and only need to run once.

```sh
npm install --prefix tests/CoastCarry.Checks --no-save --package-lock=false playwright@1.62.1
node tests/CoastCarry.Checks/node_modules/playwright/cli.js install chromium
dotnet restore CoastCarry.slnx --locked-mode
dotnet run --no-restore --project tests/CoastCarry.Checks -- --browser
```

If Chromium is already installed, you can point `COAST_TEST_CHROMIUM` at its executable and skip the browser download. On Windows, use `npm.cmd` if PowerShell blocks the npm script.

The .NET runner prompts for the local postgres password and starts a temporary server on a random loopback port. It creates a separate test database, passes a temporary mover invitation to the [browser suite](tests/CoastCarry.Checks/browser.cjs) and removes the database when the run finishes. The browser uses generated passwords and fictional customers. Expect **16 browser checks passed.** followed by the database cleanup message.

## How the code fits together

- [Program.cs](src/CoastCarry.Api/Program.cs) hosts the interface, validates access and maps HTTP routes on loopback.
- [Quotes.cs](src/CoastCarry.Api/Domain/Quotes.cs) checks dates in South African time, supported routes, both access points, quantities, extras and contact fields. Prices are fictional whole rand. The 4+ option counts as four flights.
- [QuoteStore.cs](src/CoastCarry.Api/Data/QuoteStore.cs) uses parameterised Npgsql commands. Each submission carries a unique request ID. Repeating it with the same move returns the same record. Changing the payload under that ID returns a conflict.
- [002_accounts.sql](src/CoastCarry.Api/Data/002_accounts.sql) keeps the submitted move and inventory together in JSONB. Relational columns store ownership, price components, amount, status and timestamps. The immutable input and calculated suggestion remain available after an offer.
- [LocalSetup.cs](src/CoastCarry.Api/LocalSetup.cs) sets up the local database. [AccountStore.cs](src/CoastCarry.Api/Data/AccountStore.cs) uses the ASP.NET Core Identity password hasher and stores the salted hashes in PostgreSQL.
- [app.js](src/CoastCarry.Api/wwwroot/app.js) connects the form and dashboard to the API. A refresh retrieves the latest saved state.
- [Program.cs in the checks project](tests/CoastCarry.Checks/Program.cs) runs the HTTP and database checks, including competing decisions.

## API reference

The browser sends `X-Coast-Client: web` to every API endpoint. The server checks the Origin when present. Registration and sign-in issue a per-session HttpOnly, SameSite=Strict cookie and return a separate selector. The browser stores the selector in session storage and sends it in `X-Coast-Session`. Authenticated requests require both. Use the same loopback address throughout. The local HTTP demo uses development-only cookie settings.

A reference such as CC-1001 uses the numeric path segment 1001. Send JSON in POST requests. The server rejects unrecognised fields and limits account registration and sign-in to a combined 20 requests per minute per running instance.

| Method | Route | Who | Behaviour |
| --- | --- | --- | --- |
| GET | /health | Local | Checks the database schema. |
| GET | /api/auth/setup | Local | Returns whether the mover invitation is still needed. |
| POST | /api/auth/register | Local | Takes displayName, email and password. A mover also provides the invitation. The trimmed name must contain 2–48 Unicode code points and no control characters. Returns 400 for invalid input, 201 on success or 409 on conflict. |
| POST | /api/auth/login | Local | Takes email and password. Returns the user and session selector on success. |
| POST | /api/auth/logout | Both | Ends only the current session and clears its cookie. |
| GET | /api/me | Both | Returns account ID, display name, email, mover flag and expiry. |
| POST | /api/quotes | Customer | Accepts a requestId UUID and a move object. Returns 201 on creation or 200 on an identical retry. |
| GET | /api/quotes | Both | Lists the customer’s own requests or all requests for the mover. |
| GET | /api/quotes/{number} | Both | Retrieves one visible quote. Unknown or inaccessible records give 404. |
| POST | /api/quotes/{number}/offer | Mover | Accepts an integer amount and optional comment for a Requested quote. |
| POST | /api/quotes/{number}/decision | Customer | Accepts a decisionStatus of Accepted or Declined for an owned Quoted record. |
| GET | /api/quotes/{number}/collection-windows | Customer | Availability for the owner’s accepted quote. Returns morning and afternoon as Open, Closed or Taken. |

The [booking API](M3A-BOOKINGS.md#contract) adds a request, list, detail and mover decision endpoint. It uses the same authentication and numeric route IDs.

A guarded SQL update checks the current status at write time. Two simultaneous decisions cannot both change the same record. The losing request receives HTTP 409 and the interface reloads the stored decision. Missing credentials return 401, invalid input returns 400, and a disallowed role returns 403.

## Troubleshooting

- **Connection failure** — review the reported stage and error type. For an empty prompt, type the password manually. For a refused connection, check the PostgreSQL service and port in pgAdmin. The local setup assumes a postgres administrator and a database named postgres. Confirm that the server is for development.
- **Existing name or missing settings** — stop. Restore the matching local settings file if available. Do not delete existing databases. If setup was interrupted, inspect the created role and database with the local administrator before retrying.
- **The app closes, or port 5188 is in use** — run from PowerShell so the error stays visible. Close only an earlier Coast & Carry session. Check that the SDK is present with `dotnet --list-sdks`.
- **Invitation rejected** — use the current terminal invitation once with a new fictional email. If the desk has already been registered, use its existing sign-in. Keep all credentials private.
- **Sign-in expired** — sign in again after restarting the app or reaching eight hours. A 429 response means you should wait a minute before retrying.
- **Blank form after refresh** — unsent drafts are temporary. Open **My quotes** to check for an existing submission before resending.

## Scope

Use this build on a trusted local development machine with fictional data only. The app has no public hosting, email verification, password recovery, payments or mover scheduling screen. Customer bookings stay in the local database. Mover decisions currently use the API. The database login is still stored locally in plain text. Keep it private. A public service would also need managed secrets, HTTPS, stronger rate controls, operational monitoring and a data retention policy. For the earlier Windows walkthrough see [the M1.1 report](VERIFICATION.md).
