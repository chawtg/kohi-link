# Coordinator bootstrap

Run this deployment-only command from the repository root to create the first
Coordinator account:

```sh
dotnet run --project tools/KohiLink.Bootstrap
```

Before running it, provide the database connection string as the
`ConnectionStrings__Default` environment variable. Do not put credentials in
the command, a checked-in file, or shell history. In deployment, set it through
the platform's secret manager. For a local terminal, enter it at a hidden
prompt. The terminal does not display the connection string while you type or
paste it:

```bash
printf 'Neon direct .NET/Npgsql connection string (input hidden): '
read -r -s ConnectionStrings__Default
printf '\n'
export ConnectionStrings__Default
dotnet run --project tools/KohiLink.Bootstrap
unset ConnectionStrings__Default
```

The CLI exits with a clear message if the environment variable is missing. Run
it in an interactive terminal: it prompts for the name and email, hides
password input, and asks for the password twice. The password must be 8–64
characters.

The command applies pending database migrations and ensures the application
roles exist before provisioning. Account creation and Coordinator-role
assignment are one database transaction. Concurrent invocations are serialized;
after the first Coordinator is created, later invocations refuse to create
another. The command emits no password or account data to logs.

Exit codes: `0` for success, `1` when bootstrap is already complete, and `2` for
invalid input or non-interactive use. It does not expose an API endpoint.
