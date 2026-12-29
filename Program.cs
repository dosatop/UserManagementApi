using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UserManagementApi.Models;
using UserManagementApi.Data;
using UserManagementApi.Services;
using Microsoft.OpenApi;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using UserManagementApi.Services.Interfaces;
using UserManagementApi.Configuration;
using Quartz;
using System.Text.Json.Serialization;
using FirebaseAdmin;
using Google.Apis.Auth.OAuth2;

var builder = WebApplication.CreateBuilder(args);

// ---- Firebase (push notifications) ---------------------------------
// Put the whole service-account JSON in one env var on Render:
//   FIREBASE_CREDENTIALS_JSON = { "type": "service_account", ... }
// Without it the API still runs; pushes are just skipped.
var firebaseJson =
    builder.Configuration["Firebase:CredentialsJson"] ??
    Environment.GetEnvironmentVariable("FIREBASE_CREDENTIALS_JSON");

if (!string.IsNullOrWhiteSpace(firebaseJson) && FirebaseApp.DefaultInstance == null)
{
    // Only accepts a service-account key, which is what Firebase gives you.
    var credential = CredentialFactory
        .FromJson<ServiceAccountCredential>(firebaseJson)
        .ToGoogleCredential();

    FirebaseApp.Create(new AppOptions { Credential = credential });
}

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter()
        );
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter JWT token"
    });

    options.AddSecurityRequirement(document =>
        new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = []
        });
});

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddIdentity<User, IdentityRole>(options =>
{
    options.User.RequireUniqueEmail = true;
    // 6-digit codes instead of long link tokens for email verification
    options.Tokens.EmailConfirmationTokenProvider = TokenOptions.DefaultEmailProvider;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,

            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],

            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(
                    builder.Configuration["Jwt:Key"]!
                ))
        };
    });

builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<RolesService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<ICurrentUserService, UserService>();
builder.Services.AddScoped<IStudentService, StudentService>();
builder.Services.AddScoped<ITeacherService, TeacherService>();
builder.Services.AddScoped<IUserManagementService, UserManagementService>();
builder.Services.AddScoped<ICurrentUserService, UserService>();
builder.Services.AddScoped<ISuperAdminService, SuperAdminService>();
builder.Services.AddScoped<
    ITeacherClassService,
    TeacherClassService>();
builder.Services.AddScoped<
ITeacherSubjectService,
TeacherSubjectService>();
builder.Services.AddScoped<
    IClassService,
    ClassService>();
builder.Services.AddScoped<
ISubjectService,
SubjectService>();
// builder.Services.AddScoped<
// ITeacherAssignmentService,
// TeacherAssignmentService>();
builder.Services.AddScoped<
IParentService,
ParentService>();
builder.Services.AddScoped<
IParentPortalService,
ParentPortalService>();
builder.Services.AddScoped<
IStudentPortalService,
StudentPortalService>();
builder.Services.AddScoped<
IResultGradingService,
ResultGradingService>();
builder.Services.AddScoped<
    ITeacherPortalService,
    TeacherPortalService>();
builder.Services.AddScoped<
IAcademicSessionService,
AcademicSessionService>();
builder.Services.AddScoped<IAcademicTermService, AcademicTermService>();

builder.Services.AddScoped<IResultImportService, ResultImportService>();
builder.Services.AddScoped<IDepartmentService, DepartmentService>();
builder.Services.AddScoped<ITradeService, TradeService>();
builder.Services.AddScoped<IClassSubjectService, ClassSubjectService>();


builder.Services.AddScoped<IResultService, ResultService>();

builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddScoped<ITeacherPortalService, TeacherPortalService>();
builder.Services.AddQuartz(q =>
{
    var jobKey = new JobKey("my-job");

    q.AddJob<MyJob>(options =>
        options.WithIdentity(jobKey));

    q.AddTrigger(options => options
        .ForJob(jobKey)
        .WithIdentity("keep-alive-trigger")
        .WithSimpleSchedule(x => x.WithIntervalInMinutes(5).RepeatForever()));
});

builder.Services.AddQuartzHostedService(options =>
{
    options.WaitForJobsToComplete = true;
});


builder.Services.Configure<SeedAdminSettings>(
    builder.Configuration.GetSection("SeedAdmin"));

     
// ---- Announcements ---------------------------------------------------
builder.Services.AddScoped<IPushNotificationService, FcmPushNotificationService>();
builder.Services.AddScoped<IAnnouncementService, AnnouncementService>();
// Email: Gmail SMTP by default. Set EMAIL_PROVIDER to brevo or resend to
// send over HTTPS instead, for hosts that block outgoing SMTP ports.
switch (builder.Configuration["EMAIL_PROVIDER"]?.Trim().ToLowerInvariant())
{
    case "brevo":
        builder.Services.AddHttpClient<IEmailService, BrevoEmailService>();
        break;
    case "resend":
        builder.Services.AddHttpClient<IEmailService, ResendEmailService>();
        break;
    default:
        builder.Services.AddScoped<IEmailService, GmailSmtpEmailService>();
        break;
}

builder.Services.AddMemoryCache();
builder.Services.AddScoped<IEmailVerificationService, EmailVerificationService>();
builder.Services.AddScoped<IPasswordResetService, PasswordResetService>();
 

var app = builder.Build();


using (var scope = app.Services.CreateScope())
{
    var rolesService = scope.ServiceProvider.GetRequiredService<RolesService>();

    // await rolesService.EnsureRolesExistAsync();
    await IdentitySeeder.SeedAsync(
        scope.ServiceProvider);
}

app.UseSwagger();
app.UseSwaggerUI();

// app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
