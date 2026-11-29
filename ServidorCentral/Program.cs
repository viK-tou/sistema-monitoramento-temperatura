using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;

var builder = WebApplication.CreateBuilder(args);
var pastaChaves = Path.Combine(builder.Environment.ContentRootPath, "chaves-sessao");
Directory.CreateDirectory(pastaChaves);
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(pastaChaves));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o => {
    o.Cookie.HttpOnly = true; o.Cookie.SameSite = SameSiteMode.Strict;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<EstadoMonitoramento>();
builder.Services.AddSingleton(new BancoLeituras(builder.Configuration["BancoLeituras:Caminho"] ?? Path.Combine(builder.Environment.ContentRootPath, "leituras.db")));
builder.Services.AddHostedService<MonitoramentoWorker>();
var app = builder.Build();
var banco = new BancoUsuarios(Path.Combine(app.Environment.ContentRootPath, "usuarios.db"));
banco.Inicializar();
app.Services.GetRequiredService<BancoLeituras>().Inicializar();
if (args.Contains("--cadastrar-usuario"))
{
    Console.Write("Crachá (7 dígitos): "); var cracha = Console.ReadLine() ?? "";
    Console.Write("Categoria (recepcao, laboratorio, administrativo): "); var categoria = Console.ReadLine() ?? "";
    Console.Write("Senha (5 caracteres): "); var senha = LerSenha();
    try { banco.Cadastrar(cracha, senha, categoria); Console.WriteLine("Usuário cadastrado."); }
    catch (Exception ex) { Console.Error.WriteLine(ex.Message); Environment.ExitCode = 1; }
    return;
}
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.Use(async (context, next) => {
    if (context.Request.Path.StartsWithSegments("/api") && !context.Request.Path.Equals("/api/login") && context.User.Identity?.IsAuthenticated != true)
    { context.Response.StatusCode = 401; return; }
    await next();
});

app.MapPost("/api/login", async (LoginRequest request, HttpContext context) => {
    var usuario = banco.Autenticar(request.Cracha, request.Senha);
    if (usuario is null) return Results.Json(new { erro = "Crachá ou senha inválidos." }, statusCode: 401);
    var ipFicticio = usuario.Value.Categoria == "administrativo"
        ? $"198.51.100.{System.Security.Cryptography.RandomNumberGenerator.GetInt32(1, 255)}"
        : $"192.0.2.{int.Parse(usuario.Value.Cracha) % 254 + 1}";
    var claims = new[] { new Claim(ClaimTypes.Name, usuario.Value.Cracha), new Claim(ClaimTypes.Role, usuario.Value.Categoria), new Claim("ip_ficticio", ipFicticio) };
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
    return Results.Ok(new { cracha = usuario.Value.Cracha, categoria = usuario.Value.Categoria, ipFicticio });
});
app.MapGet("/api/sessao", (HttpContext context) => Results.Ok(new { cracha = context.User.Identity!.Name, categoria = context.User.FindFirstValue(ClaimTypes.Role), ipFicticio = context.User.FindFirstValue("ip_ficticio") }));
app.MapPost("/api/sair", async (HttpContext context) => { await context.SignOutAsync(); return Results.Ok(new { saiu = true }); });

app.MapGet("/api/sensores", (EstadoMonitoramento estado) => estado.Leituras.Values.OrderBy(x => x.Ambiente));
app.MapGet("/api/alertas", (EstadoMonitoramento estado) => estado.Alertas.ToArray());
app.MapGet("/api/auditoria", (EstadoMonitoramento estado) => estado.Auditoria.ToArray());
app.MapGet("/api/relatorios", (int? periodoMinutos, BancoLeituras bancoLeituras) =>
{
    var periodo = Math.Clamp(periodoMinutos ?? 60, 1, 10_080);
    return bancoLeituras.Consultar(periodo)
        .GroupBy(x => new { x.Sensor, x.Ambiente, x.Categoria }).OrderBy(x => x.Key.Ambiente)
        .Select(x => new RelatorioSensor(x.Key.Sensor, x.Key.Ambiente, x.Key.Categoria, periodo, x.Count(),
            x.Min(y => y.Temperatura), x.Average(y => y.Temperatura), x.Max(y => y.Temperatura), x.MaxBy(y => y.Horario)!.Horario));
});
app.MapGet("/api/historico", (int? periodoMinutos, BancoLeituras bancoLeituras) =>
    bancoLeituras.Consultar(Math.Clamp(periodoMinutos ?? 60, 1, 10_080)));
app.MapPut("/api/sensores/{sensorId}/temperatura", async (string sensorId, AlterarTemperaturaRequest request,
    IHttpClientFactory httpFactory, EstadoMonitoramento estado, IConfiguration config, HttpContext context) =>
{
    if (!context.User.IsInRole("administrativo")) return Results.StatusCode(403);
    if (!request.Autorizado) return Results.BadRequest(new { erro = "A confirmação de autorização é obrigatória para alterar a temperatura." });
    if (!double.IsFinite(request.Temperatura)) return Results.BadRequest(new { erro = "Informe uma temperatura numérica válida." });
    var sensor = estado.Leituras.Values.FirstOrDefault(x => string.Equals(x.Sensor, sensorId, StringComparison.OrdinalIgnoreCase));
    if (sensor is null) return Results.NotFound(new { erro = "Sensor ainda não encontrado pelo monitoramento." });
    var urls = config.GetSection("Sensores:Urls").Get<string[]>() ?? [];
    var sensorUrl = urls.FirstOrDefault(url => string.Equals(ObterIdSensor(estado, url), sensorId, StringComparison.OrdinalIgnoreCase));
    if (sensorUrl is null) return Results.NotFound(new { erro = "URL do sensor não está configurada." });
    try
    {
        var response = await httpFactory.CreateClient().PutAsJsonAsync($"{sensorUrl.TrimEnd('/')}/api/sensor/temperatura", new { temperatura = request.Temperatura });
        if (!response.IsSuccessStatusCode) return Results.StatusCode((int)response.StatusCode);
        var auditoria = new RegistroAlteracao(context.User.Identity!.Name!, DateTimeOffset.Now, sensor.Sensor, sensor.Ambiente,
            context.User.FindFirstValue("ip_ficticio") ?? "indisponível", "IP fictício da sessão", request.Temperatura, true);
        estado.Auditoria.Enqueue(auditoria);
        return Results.Ok(auditoria);
    }
    catch (HttpRequestException) { return Results.Problem("Não foi possível acessar o sensor.", statusCode: (int)HttpStatusCode.BadGateway); }
});
app.Run();

static string? ObterIdSensor(EstadoMonitoramento estado, string url) => estado.Leituras.Values.FirstOrDefault(x => string.Equals(x.Url, url, StringComparison.OrdinalIgnoreCase))?.Sensor;
static string LerSenha() { var senha = new System.Text.StringBuilder(); while (true) { var tecla = Console.ReadKey(true); if (tecla.Key == ConsoleKey.Enter) break; if (tecla.Key == ConsoleKey.Backspace) { if (senha.Length > 0) senha.Length--; } else if (!char.IsControl(tecla.KeyChar)) senha.Append(tecla.KeyChar); } Console.WriteLine(); return senha.ToString(); }
internal sealed record LoginRequest(string? Cracha, string? Senha);
internal sealed record AlterarTemperaturaRequest(double Temperatura, bool Autorizado);
internal sealed record LeituraSensor(string Sensor, string Ambiente, string Categoria, double Temperatura, string Unidade, DateTimeOffset Horario, bool Online, string Url);
internal sealed record LeituraHistorica(string Sensor, string Ambiente, string Categoria, double Temperatura, DateTimeOffset Horario);
internal sealed record RelatorioSensor(string Sensor, string Ambiente, string Categoria, int PeriodoMinutos, int Amostras, double Minima, double Media, double Maxima, DateTimeOffset UltimaLeitura);
internal sealed record AlertaTemperatura(string Tipo, string Sensor, string Ambiente, double Temperatura, double? Limite, string Mensagem, DateTimeOffset Horario);
internal sealed record RegistroAlteracao(string Usuario, DateTimeOffset Horario, string Sensor, string Ambiente, string Origem, string Localizacao, double Temperatura, bool Autorizado);

internal sealed class EstadoMonitoramento
{
    public ConcurrentDictionary<string, LeituraSensor> Leituras { get; } = new(StringComparer.OrdinalIgnoreCase);
    public ConcurrentQueue<LeituraHistorica> Historico { get; } = new();
    public ConcurrentQueue<AlertaTemperatura> Alertas { get; } = new();
    public ConcurrentQueue<RegistroAlteracao> Auditoria { get; } = new();
    public ConcurrentDictionary<string, double> TemperaturasAnteriores { get; } = new(StringComparer.OrdinalIgnoreCase);
    public ConcurrentDictionary<string, ConcurrentQueue<DateTimeOffset>> VariacoesRecentes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public ConcurrentDictionary<string, bool> AlertasVariacaoAtivos { get; } = new(StringComparer.OrdinalIgnoreCase);
    public ConcurrentDictionary<string, bool> AlertasLimiteAtivos { get; } = new(StringComparer.OrdinalIgnoreCase);
    public void RegistrarLeitura(LeituraHistorica leitura) { Historico.Enqueue(leitura); while (Historico.Count > 10_000) Historico.TryDequeue(out _); }
}

internal sealed class MonitoramentoWorker(IHttpClientFactory httpFactory, IConfiguration config, EstadoMonitoramento estado, BancoLeituras bancoLeituras, ILogger<MonitoramentoWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var urls = config.GetSection("Sensores:Urls").Get<string[]>() ?? [];
        var variacaoMinima = config.GetValue<double>("Monitoramento:VariacaoMinimaCelsius");
        var quantidadeMaxima = config.GetValue<int>("Monitoramento:QuantidadeMaximaVariacoes");
        var janelaMinutos = config.GetValue<int>("Monitoramento:JanelaMinutos");
        var intervalo = config.GetValue<int>("Monitoramento:IntervaloSegundos", 60);
        var limitesPorZona = config.GetSection("ControleAutomatico:LimitesPorZona").Get<Dictionary<string, double>>() ?? new(StringComparer.OrdinalIgnoreCase);
        if (urls.Length == 0 || variacaoMinima <= 0 || quantidadeMaxima < 0 || janelaMinutos <= 0 || intervalo <= 0) { logger.LogError("Configure URLs e parâmetros de monitoramento válidos."); return; }
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalo));
        do
        {
            foreach (var url in urls)
            {
                try
                {
                    var client = httpFactory.CreateClient(); client.Timeout = TimeSpan.FromSeconds(3);
                    var leitura = await client.GetFromJsonAsync<LeituraSensorDto>($"{url.TrimEnd('/')}/api/sensor", stoppingToken);
                    if (leitura is null) continue;
                    var agora = DateTimeOffset.Now;
                    estado.Leituras[leitura.Sensor] = new LeituraSensor(leitura.Sensor, leitura.Ambiente, leitura.Categoria, leitura.Temperatura, leitura.Unidade, leitura.Horario, true, url);
                    var registro = new LeituraHistorica(leitura.Sensor, leitura.Ambiente, leitura.Categoria, leitura.Temperatura, leitura.Horario);
                    if (bancoLeituras.Registrar(registro))
                    {
                        estado.RegistrarLeitura(registro);
                        VerificarLimiteDaZona(leitura, agora); VerificarVariacao(leitura, agora);
                        estado.TemperaturasAnteriores[leitura.Sensor] = leitura.Temperatura;
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
                {
                    logger.LogWarning("Sensor em {Url} indisponível: {Motivo}", url, ex.Message);
                    var sensorAtual = estado.Leituras.Values.FirstOrDefault(x => x.Url == url);
                    if (sensorAtual is not null) estado.Leituras[sensorAtual.Sensor] = sensorAtual with { Online = false };
                }
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));

        void VerificarLimiteDaZona(LeituraSensorDto leitura, DateTimeOffset agora)
        {
            if (!limitesPorZona.TryGetValue(leitura.Ambiente, out var limite)) return;
            if (leitura.Temperatura > limite && estado.AlertasLimiteAtivos.TryAdd(leitura.Sensor, true))
                estado.Alertas.Enqueue(new AlertaTemperatura("limite", leitura.Sensor, leitura.Ambiente, leitura.Temperatura, limite, $"Temperatura da zona acima do limite configurado ({limite:F1} °C).", agora));
            else if (leitura.Temperatura <= limite) estado.AlertasLimiteAtivos.TryRemove(leitura.Sensor, out _);
        }
        void VerificarVariacao(LeituraSensorDto leitura, DateTimeOffset agora)
        {
            if (!estado.TemperaturasAnteriores.TryGetValue(leitura.Sensor, out var anterior)) return;
            var variacao = Math.Abs(leitura.Temperatura - anterior);
            var variacoes = estado.VariacoesRecentes.GetOrAdd(leitura.Sensor, _ => new ConcurrentQueue<DateTimeOffset>());
            if (variacao >= variacaoMinima) variacoes.Enqueue(agora);
            while (variacoes.TryPeek(out var primeira) && primeira < agora.AddMinutes(-janelaMinutos)) variacoes.TryDequeue(out _);
            if (variacoes.Count > quantidadeMaxima && estado.AlertasVariacaoAtivos.TryAdd(leitura.Sensor, true))
                estado.Alertas.Enqueue(new AlertaTemperatura("variação", leitura.Sensor, leitura.Ambiente, leitura.Temperatura, null, $"Variações recorrentes detectadas: {variacoes.Count} em {janelaMinutos} min.", agora));
            else if (variacoes.Count <= quantidadeMaxima) estado.AlertasVariacaoAtivos.TryRemove(leitura.Sensor, out _);
        }
    }
}
internal sealed record LeituraSensorDto(string Sensor, string Ambiente, string Categoria, double Temperatura, string Unidade, DateTimeOffset Horario);
