# Task 5: User Management

A user management web app with registration, sign-in and a users table where any signed-in user
can block, unblock or delete accounts, including their own.

Built with ASP.NET Core 9 (Razor Pages), EF Core / Npgsql and PostgreSQL. Bootstrap 5.3.3 and
Bootstrap Icons 1.11.3 are bundled in `wwwroot/lib/`.

## What it does

- Registration and sign-in with a cookie. Anonymous visitors can only open the login and
  registration pages.
- Registration works immediately; the confirmation e-mail is queued and sent in the background.
  The link in the e-mail changes the status from Unverified to Active. A blocked account stays
  blocked. Links are valid for 24 hours.
- Any non-empty password is accepted. Passwords are stored hashed.
- Users table: checkbox, name, e-mail, status (Unverified, Active, Blocked) and last seen time,
  sorted by last seen with the newest first. The current user is marked "You".
- Toolbar above the table: Block (text button), Unblock (icon), Delete (icon), Delete unverified
  (icon). The icon buttons have tooltips. There are no buttons inside the rows. A button is
  enabled only when the current selection allows that action.
- Select all / deselect all is the checkbox in the table header. The leftmost cell of every row
  is a checkbox without a label.
- Blocked users cannot sign in. If a signed-in user is blocked or deleted, their next request
  signs them out and redirects to the login page. This includes blocking or deleting yourself.
- Deleted users are removed from the table and can register again with the same e-mail.
- Status messages after every action, validation messages on the forms, a filter box for the table.

## Unique e-mail index

E-mail uniqueness is enforced by the database, not by a query in the application code. The
`InitialCreate` migration creates an expression index on the `users` table:

```sql
CREATE UNIQUE INDEX ux_users_email_lower ON users (lower(email));
```

The index is case-insensitive, so it holds no matter how many registrations arrive at the same
time. Registration inserts the row and catches the PostgreSQL unique violation
(`PostgresErrorCodes.UniqueViolation`, SQLSTATE 23505). A duplicate address is an expected case,
so the form shows it as an informational message: "An account with this e-mail already exists.
Sign in with this address or use a different e-mail."

## E-mail

The confirmation message is put into an in-memory queue on registration and sent by a background
service, with three attempts. Settings:

- `Email__ResendApiKey`: when set, messages go through the Resend HTTPS API. `Email__From` sets the
  sender, default `User Management <onboarding@resend.dev>`.
- `Smtp__Host`, `Smtp__Port`, `Smtp__User`, `Smtp__Password`, `Smtp__From`: SMTP server used with
  MailKit when no Resend key is set. Render's free plan blocks outbound SMTP ports, so the
  deployed instance uses Resend.
- In Development, if neither is set, each message is written to a text file in `outbox/` so the
  confirmation link can be tested locally.

## Database

The connection string is read from `ConnectionStrings__DefaultConnection` or `DATABASE_URL`.
Both key=value strings and `postgres://` URLs (as shown by Neon and Render) are accepted.
Migrations run automatically at startup.

## Run locally

Needs the .NET 9 SDK and a PostgreSQL database.

```
$env:ConnectionStrings__DefaultConnection = "Host=...;Port=5432;Database=...;Username=...;Password=...;SSL Mode=Require"
dotnet run --project task5.csproj
```

Open http://localhost:8080. Set `PORT` to listen on another port. In Development without SMTP
settings, the confirmation mail is saved in `outbox/`.

Tests, with the server running on port 5100:

```
$env:PORT = "5100"
$env:ConnectionStrings__DefaultConnection = "..."
$env:Email__OutboxDir = "$PWD\outbox"
dotnet run --project task5.csproj

# in another terminal:
pwsh ./test.ps1 -Base http://127.0.0.1:5100 -Outbox "$PWD\outbox"
```

`test.ps1` covers registration, e-mail confirmation, login, the toolbar actions, self-block and
self-delete sign-out, and registering again after deletion.

## Docker and Render

```
docker build -t task5 .
docker run -p 8080:8080 -e ConnectionStrings__DefaultConnection="..." task5
```

`render.yaml` is a Render Blueprint for the Docker web service (free plan, health check
`/health`, auto deploy on push). The database can be any PostgreSQL instance.

## Project layout

- `Program.cs`: services, authentication, middleware, health endpoint
- `Data/`: `User`, `UserStatus`, `AppDbContext`, `DatabaseConnection`
- `Migrations/`: EF Core migrations, including the unique e-mail index
- `Middleware/ActiveUserMiddleware.cs`: user exists and is not blocked on every signed-in request
- `Services/`: e-mail queue and background sender
- `Pages/`: login, registration, e-mail confirmation, logout, users table
- `wwwroot/`: Bootstrap, Bootstrap Icons, site CSS and JS
- `test.ps1`: HTTP test script
- `Dockerfile`, `.dockerignore`, `render.yaml`: deployment
