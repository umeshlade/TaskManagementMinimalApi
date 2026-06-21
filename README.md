# Task Management API — Minimal API Demo

A small but realistic Minimal API: a task tracker an internal team might use,
with JWT authentication and role-based authorization (Member vs Admin).

## What it demonstrates

- Minimal API endpoint routing (`MapGet`, `MapPost`, `MapPut`, `MapDelete`)
- `MapGroup` for organizing related endpoints under `/tasks`
- JWT bearer authentication (`AddJwtBearer`)
- Role-based authorization policies (`RequireAuthorization("AdminOnly")`)
- Injecting `ClaimsPrincipal` directly into an endpoint handler
- EF Core with an in-memory database (no SQL Server install needed to run this)

## Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download)

## Run it

```bash
cd TaskApi
dotnet restore
dotnet run
```

By default Kestrel will print the listening URL, typically:

```
Now listening on: http://localhost:5000
```

(If your machine assigns a different port, use that one in the requests below.)

## Try it out

Open `TaskApi.http` in VS Code with the **REST Client** extension (or Visual
Studio 2022, which runs `.http` files natively), and run the requests in
order:

1. `GET /health` — public, no token needed
2. `POST /auth/login` as `alice` / `alice123` (role: Member)
3. `POST /auth/login` as `bob` / `bob123` (role: Admin)
4. Paste the returned tokens into the `@memberToken` / `@adminToken` variables
5. Try listing tasks, creating a task, completing a task
6. Try deleting a task as `alice` → expect `403 Forbidden`
7. Try deleting a task as `bob` → expect `204 No Content`
8. Try listing tasks with no `Authorization` header → expect `401 Unauthorized`

### Or test with curl

```bash
# Login
curl -X POST http://localhost:5000/auth/login \
  -H "Content-Type: application/json" \
  -d '{"username":"alice","password":"alice123"}'

# Copy the token from the response, then:
curl http://localhost:5000/tasks \
  -H "Authorization: Bearer YOUR_TOKEN_HERE"
```

## Notes for production use

- Replace the hardcoded `demoUsers` dictionary in `/auth/login` with a real
  user store and hashed passwords (e.g. ASP.NET Core Identity or BCrypt).
- Replace `UseInMemoryDatabase` with `UseSqlServer`/`UseNpgsql` and add
  migrations (see the EF Core guide for that workflow).
- Move the JWT signing key out of `appsettings.json` into a secret manager
  (Azure Key Vault, AWS Secrets Manager, user-secrets locally) — never commit
  a real signing key to source control.
- Add `app.UseHttpsRedirection()` and serve over HTTPS in any real deployment.
