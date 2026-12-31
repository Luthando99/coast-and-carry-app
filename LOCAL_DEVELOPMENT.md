# Coast & Carry · Local development

[Project overview](README.md) · [Verification](VERIFICATION.md)

## Check the connection before first setup

Extract this complete folder separately from any older build. In the folder with `CoastCarry.slnx`, run `.\Diagnose.cmd` in PowerShell. It restores and builds the code, then runs a read-only query against the local PostgreSQL server using the same driver as the app. It checks for a settings file without reading its contents. It creates no database, roles, schema or saved passwords. This check does not test permissions to create a database or role.

Type the local PostgreSQL `postgres` password at the hidden prompt and press Enter. The check closes after printing the result. Keep credentials, settings and temporary demo access codes private.

- **CHECK PASSED** means the administrator login succeeded and the database, role and settings file are absent. Run `.\Start.cmd` and enter the same password when prompted. Open [the health check](http://127.0.0.1:5187/health) while the terminal is running. Look for `{"status":"ready","database":"PostgreSQL"}`.
- **Existing items** means this is not a clean first setup. If setup previously failed, review the local state before proceeding. Never delete existing items to force a retry.
- **STEP / ERROR / TYPE** indicate where setup stopped. These three lines are designed to be shared without passwords or access codes. The app does not print SQL or raw driver messages. Password input is hidden even when typed correctly.
- On macOS or Linux, use `dotnet run --no-launch-profile --project src/CoastCarry.Api -- --diagnose` from the project root.

## First run on Windows

You need the .NET 10 SDK, a running local PostgreSQL server and internet access for the initial NuGet restore. Use your normal Windows account. A Node installation and Docker are unnecessary.

1. Extract the ZIP into a fresh folder outside any other project. Open the folder containing **Start.cmd**. In File Explorer you can type `pwsh` in the address bar and press Enter to open PowerShell there.
2. If you use the usual PostgreSQL port 5432, run the command below. If yours differs, use the port example further down before first setup.
3. At the hidden password prompt enter the password of the **local postgres database administrator**. No characters will appear as you type. Enter it only at this prompt, never in chat, screenshots, command arguments or source files.
4. Keep the terminal running. Open [the local app](http://127.0.0.1:5187/) and paste the **Customer A** access code from the terminal. Only paste the code, without its label. The access code and database password have different purposes.

```powershell
.\Start.cmd
```

**What first setup changes.** It checks the server at 127.0.0.1 for existing names, then creates the role `coast_carry_app` and the database `coast_carry_dev`. It installs the quote tables in that database. It stops on a name collision, and contains no reset or deletion of an existing development database. The app role owns this development database and has no superuser, role-creation or database-creation privileges. Your PostgreSQL instance may still grant default PUBLIC privileges elsewhere. For a completely separate server, point first setup at a dedicated local PostgreSQL instance.

The administrator password is used in memory during setup. A separate random app password and the selected database port are saved as **plain text** in the current user's `%LOCALAPPDATA%\CoastCarry\local-v1.json`. Protect this file, keep it out of Git and avoid sharing its contents. Subsequent runs reuse it. Stopping the app with Ctrl+C keeps submitted quotes and discards the current access codes. Unsaved draft fields are held only in page memory.

For a non-default PostgreSQL port, change the example value to match your local installation before running setup.

```powershell
$env:COAST_PG_PORT = '5433'
.\Start.cmd
```

## Try both sides in two tabs

| Action | Expected result |
| --- | --- |
| Customer A chooses **Try a sample move**, then continues through inventory, contact and review. | Berea to Melville, one sofa, four boxes, three flights at collection and ground floor at delivery. |
| Select **Request quote** and **Open mover tab**. Paste the terminal’s **Mover** code. | A new request appears in **Mover desk**. |
| Open the request. | Route R2 800 + inventory R440 + stairs R450 = **R3 690**. The suggested price stays on the mover side. |
| Enter **3800** and a note about wrapping the sofa. Choose **Offer price**. | The request changes to Quoted. |
| Return to the first tab. Choose **View my request** or **Refresh status**. Accept and confirm. | Both views show **R3 800** and Accepted after refresh. |
| Open a fresh tab with **Customer B**. | Customer A’s move is absent from **My quotes**. |

Select the role name in the header to sign out. The app uses a separate local code per sample identity, stored in the tab’s session storage. The codes are printed again with fresh values each time the server starts. Anyone who can read the terminal can access all demo roles. Do not expose this app to a network or store real customer information in it.

## Running the checks

After first setup, Ctrl+C stops the running app. From the same folder run the following.

```powershell
.\Start.cmd check
```

The checks request the local postgres password to create a uniquely named `coast_carry_check_…` database owned by the app role. The check runner starts the API on temporary loopback ports and exercises the endpoints against real PostgreSQL. It drops only that generated test database in a finally block. It leaves the development records alone. Let it finish before closing the terminal. Expected final line is **41 checks passed.** See [the verification record](VERIFICATION.md).

For Linux, macOS or a manual launch, run these commands from the extracted project root. The first two start the app. Use the last one separately to run the checks.

```sh
dotnet restore CoastCarry.slnx --locked-mode
dotnet run --no-restore --project src/CoastCarry.Api
dotnet run --no-restore --project tests/CoastCarry.Checks
```

## How the code fits together

- [Program.cs](src/CoastCarry.Api/Program.cs) hosts the interface, validates access and maps HTTP routes on loopback.
- [Quotes.cs](src/CoastCarry.Api/Domain/Quotes.cs) checks dates in South African time, supported routes, both access points, quantities, extras and contact fields. Prices are fictional whole rand. The 4+ option counts as four flights.
- [QuoteStore.cs](src/CoastCarry.Api/Data/QuoteStore.cs) uses parameterised Npgsql commands. Each submission carries a unique request ID. Repeating it with the same move returns the same record. Changing the payload under that ID returns a conflict.
- [001_quotes.sql](src/CoastCarry.Api/Data/001_quotes.sql) keeps the submitted move and inventory together in JSONB. Relational columns store ownership, price components, amount, status and timestamps. The immutable input and calculated suggestion remain available after an offer.
- [LocalSetup.cs](src/CoastCarry.Api/LocalSetup.cs) and [LocalAccess.cs](src/CoastCarry.Api/LocalAccess.cs) handle the local database and temporary demo identities.
- [app.js](src/CoastCarry.Api/wwwroot/app.js) connects the form and dashboard to the API. A refresh retrieves the latest saved state.
- [Program.cs in the checks project](tests/CoastCarry.Checks/Program.cs) runs the HTTP and database checks, including competing decisions.

## API reference

Apart from health, requests use the current tab's access code as a Bearer token. The server determines the role. A display reference such as CC-1001 uses the numeric path segment 1001. The API accepts JSON.

| Method | Route | Who | Behaviour |
| --- | --- | --- | --- |
| GET | /health | Local | Checks the database schema. |
| GET | /api/me | Both | Returns the sample identity and role. |
| POST | /api/quotes | Customer | Accepts a requestId UUID and a move object. Returns 201 on creation or 200 on an identical retry. |
| GET | /api/quotes | Both | Lists the customer’s own requests or all requests for the mover. |
| GET | /api/quotes/{number} | Both | Retrieves one visible quote. Unknown or inaccessible records give 404. |
| POST | /api/quotes/{number}/offer | Mover | Accepts an integer amount and optional comment for a Requested quote. |
| POST | /api/quotes/{number}/decision | Customer | Accepts a decisionStatus of Accepted or Declined for an owned Quoted record. |

A guarded SQL update checks the current status at write time. Two simultaneous decisions cannot both change the same record. The losing request receives HTTP 409 and the interface reloads the stored decision. Missing credentials return 401, invalid input returns 400, and a disallowed role returns 403.

## Troubleshooting

- **Connection failure** — review the reported stage and error type. For an empty prompt, type the password manually. For a refused connection, check the PostgreSQL service and port in pgAdmin. The local setup assumes a postgres administrator and a database named postgres. Confirm that the server is for development.
- **Existing name or missing settings** — stop. Restore the matching local settings file if available. Do not delete existing databases. If setup was interrupted, inspect the created role and database with the local administrator before retrying.
- **The app closes, or port 5187 is in use** — run from PowerShell so the error stays visible. Close only an earlier Coast & Carry session. Check that the SDK is present with `dotnet --list-sdks`.
- **Access code rejected** — copy the latest value from the running terminal. If asking for help, redact all codes and passwords.
- **Blank form after refresh** — unsent drafts are temporary. Open **My quotes** to check for an existing submission before resending.

## Next milestone

Replace the terminal-issued demo identities with individual accounts and authenticated sessions. Add an explicit retention policy, pagination and operational logging before hosting publicly. No email, payment, scheduling, real customer data or production credentials are part of this project.

The Durban illustration was generated for the prototype. DM Sans, Manrope and Lucide notices are included in wwwroot/assets.
