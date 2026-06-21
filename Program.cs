// ============================================================================
// TASK MANAGEMENT API — a realistic Minimal API use case
//
// Scenario: a small internal tool a team uses to track work items.
//   - Anyone can log in with a demo account (Member or Admin role)
//   - Authenticated members can view and create tasks
//   - Only Admins can delete tasks
//   - A public health endpoint exists for load balancer checks
//
// Run it with:  dotnet run
// Then open:    http://localhost:5000/swagger  (if you add Swashbuckle)
// or test with the requests in TaskApi.http
// ============================================================================

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;



var builder = WebApplication.CreateBuilder(args);

// ----------------------------------------------------------------------
// 1. SERVICES
// ----------------------------------------------------------------------

// In-memory EF Core database — swap UseInMemoryDatabase for UseSqlServer
// in a real deployment; everything else stays the same.
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseInMemoryDatabase("TaskApiDb"));

var jwtKey = builder.Configuration["Jwt:Key"]!;
var jwtIssuer = builder.Configuration["Jwt:Issuer"]!;
var jwtAudience = builder.Configuration["Jwt:Audience"]!;

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
    
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
});

var app = builder.Build();
app.UseSwagger();
app.UseSwaggerUI();
// Seed some demo data on startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Tasks.AddRange(
        new TaskItem { Title = "Set up CI pipeline", IsDone = false, Owner = "alice" },
        new TaskItem { Title = "Write API documentation", IsDone = false, Owner = "alice" },
        new TaskItem { Title = "Review pull request #42", IsDone = true, Owner = "bob" }
    );
    db.SaveChanges();
}

// ----------------------------------------------------------------------
// 2. MIDDLEWARE PIPELINE
// ----------------------------------------------------------------------
app.UseAuthentication();
app.UseAuthorization();

// ----------------------------------------------------------------------
// 3. PUBLIC ENDPOINTS
// ----------------------------------------------------------------------

// Health check — no auth required, used by load balancers / Kubernetes
app.MapGet("/health", () => Results.Ok(new { status = "healthy", utc = DateTime.UtcNow }));

// Demo login — issues a JWT. In a real app this checks a hashed password
// against the Users table instead of the hardcoded values below.
app.MapPost("/auth/login", (LoginRequest request) =>
{
    var demoUsers = new Dictionary<string, (string Password, string Role)>
    {
        ["alice"] = ("alice123", "Member"),
        ["bob"]   = ("bob123",   "Admin")
    };

    if (!demoUsers.TryGetValue(request.Username, out var user) ||
        user.Password != request.Password)
    {
        return Results.Unauthorized();
    }

    var claims = new[]
    {
        new Claim(ClaimTypes.NameIdentifier, request.Username),
        new Claim(ClaimTypes.Name, request.Username),
        new Claim(ClaimTypes.Role, user.Role)
    };

    var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
    var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

    var token = new JwtSecurityToken(
        issuer: jwtIssuer,
        audience: jwtAudience,
        claims: claims,
        expires: DateTime.UtcNow.AddHours(2),
        signingCredentials: credentials);

    var tokenString = new JwtSecurityTokenHandler().WriteToken(token);

    return Results.Ok(new { token = tokenString, expiresInHours = 2, role = user.Role });
})
.WithName("Login");

// ----------------------------------------------------------------------
// 4. AUTHENTICATED ENDPOINTS — group under /tasks
// ----------------------------------------------------------------------
var tasks = app.MapGroup("/tasks").RequireAuthorization();

// GET /tasks — any authenticated user can list tasks
tasks.MapGet("/", async (AppDbContext db) =>
    Results.Ok(await db.Tasks.AsNoTracking().ToListAsync()));

// GET /tasks/{id}
tasks.MapGet("/{id:int}", async (int id, AppDbContext db) =>
    await db.Tasks.FindAsync(id) is TaskItem task
        ? Results.Ok(task)
        : Results.NotFound());

// POST /tasks — any authenticated user can create a task, owned by themselves
tasks.MapPost("/", async (CreateTaskRequest request, ClaimsPrincipal user, AppDbContext db) =>
{
    var owner = user.FindFirst(ClaimTypes.Name)?.Value ?? "unknown";

    var task = new TaskItem
    {
        Title = request.Title,
        IsDone = false,
        Owner = owner
    };

    db.Tasks.Add(task);
    await db.SaveChangesAsync();

    return Results.Created($"/tasks/{task.Id}", task);
});

// PUT /tasks/{id}/complete — mark a task done
tasks.MapPut("/{id:int}/complete", async (int id, AppDbContext db) =>
{
    var task = await db.Tasks.FindAsync(id);
    if (task is null) return Results.NotFound();

    task.IsDone = true;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// DELETE /tasks/{id} — Admins only
tasks.MapDelete("/{id:int}", async (int id, AppDbContext db) =>
{
    var task = await db.Tasks.FindAsync(id);
    if (task is null) return Results.NotFound();

    db.Tasks.Remove(task);
    await db.SaveChangesAsync();
    return Results.NoContent();
})
.RequireAuthorization("AdminOnly");

// GET /me — shows the current authenticated user's claims
app.MapGet("/me", (ClaimsPrincipal user) =>
{
    var username = user.FindFirst(ClaimTypes.Name)?.Value;
    var role = user.FindFirst(ClaimTypes.Role)?.Value;
    return Results.Ok(new { username, role });
})
.RequireAuthorization();

app.Run();

// ============================================================================
// SUPPORTING TYPES
// ============================================================================

record LoginRequest(string Username, string Password);
record CreateTaskRequest(string Title);

public class TaskItem
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool IsDone { get; set; }
    public string Owner { get; set; } = string.Empty;
}

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
}
