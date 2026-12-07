using System.Net.Mail;
using System.Security.Claims;
using Helpdesk.Api.Data;
using Helpdesk.Api.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Endpoints;

public record RegisterRequest(string? Name, string? Email, string? Password);
public record LoginRequest(string? Email, string? Password);
public record DemoLoginRequest(Role Role);
public record UserDto(int Id, string Name, string Email, Role Role);

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth");

        auth.MapPost("/register", async (RegisterRequest req, HelpdeskDb db, HttpContext http) =>
        {
            var name = req.Name?.Trim() ?? "";
            var email = req.Email?.Trim().ToLowerInvariant() ?? "";
            var errors = new Dictionary<string, string[]>();
            if (name.Length is < 2 or > 100) errors["name"] = ["Name must be 2–100 characters."];
            if (!IsEmail(email)) errors["email"] = ["Enter a valid email address."];
            if ((req.Password?.Length ?? 0) is < 8 or > 100) errors["password"] = ["Password must be 8–100 characters."];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            if (await db.Users.AnyAsync(u => u.Email == email))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["This email is already registered."] });

            var user = new User { Name = name, Email = email, PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password) };
            db.Users.Add(user);
            await db.SaveChangesAsync();

            await SignIn(http, user);
            return Results.Ok(ToDto(user));
        })
        .RequireRateLimiting("auth")
        .WithSummary("Create an account and sign in")
        .WithDescription("New accounts get the User role. Sets the session cookie.")
        .Produces<UserDto>()
        .ProducesValidationProblem()
        .Produces(StatusCodes.Status429TooManyRequests);

        auth.MapPost("/login", async (LoginRequest req, HelpdeskDb db, HttpContext http) =>
        {
            var email = req.Email?.Trim().ToLowerInvariant() ?? "";
            var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email);
            // Same message for "no such user" and "wrong password", so emails can't be guessed.
            if (user is null || !BCrypt.Net.BCrypt.Verify(req.Password ?? "", user.PasswordHash))
            {
                // The email is not logged: it is personal data, and could be a password typed in the wrong box.
                Log(http).LogWarning("Sign-in failed: wrong email or password");
                return Results.Problem("Wrong email or password.", statusCode: StatusCodes.Status401Unauthorized);
            }

            await SignIn(http, user);
            return Results.Ok(ToDto(user));
        })
        .RequireRateLimiting("auth")
        .WithSummary("Sign in with email and password")
        .WithDescription("Sets the session cookie. The error is the same for an unknown email and a wrong password.")
        .Produces<UserDto>()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .Produces(StatusCodes.Status429TooManyRequests);

        // One-click demo accounts, so visitors can try every role without signing up.
        auth.MapPost("/demo", async (DemoLoginRequest req, HelpdeskDb db, HttpContext http) =>
        {
            var email = Seed.DemoEmail(req.Role);
            var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email);
            if (user is null) return Results.NotFound();

            await SignIn(http, user);
            return Results.Ok(ToDto(user));
        })
        .RequireRateLimiting("auth")
        .WithSummary("Sign in as a demo user")
        .WithDescription("Body: `{ \"role\": \"User\" }`, `\"Agent\"` or `\"Admin\"`. The easiest way to try the API from this page.")
        .Produces<UserDto>()
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status429TooManyRequests);

        auth.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        })
        .WithSummary("Sign out")
        .Produces(StatusCodes.Status204NoContent);

        auth.MapGet("/me", async (ClaimsPrincipal me, HelpdeskDb db) =>
        {
            var user = await db.Users.FindAsync(me.UserId());
            return user is null ? Results.Unauthorized() : Results.Ok(ToDto(user));
        })
        .RequireAuthorization()
        .WithSummary("The signed-in user")
        .Produces<UserDto>();
    }

    private static bool IsEmail(string value) =>
        value.Length <= 200 && MailAddress.TryCreate(value, out var address) && address.Address == value;

    private static UserDto ToDto(User u) => new(u.Id, u.Name, u.Email, u.Role);

    private static ILogger Log(HttpContext http) =>
        http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Helpdesk.Auth");

    private static Task SignIn(HttpContext http, User user)
    {
        Log(http).LogInformation("User {UserId} signed in as {Role}", user.Id, user.Role);
        Claim[] claims =
        [
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Role, user.Role.ToString()),
        ];
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });
    }
}
