using System.Globalization;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var sensorId = Environment.GetEnvironmentVariable("SENSOR_ID") ?? "sensor-01";
var ambiente = Environment.GetEnvironmentVariable("SENSOR_AMBIENTE") ?? "Área de coleta e armazenamento de sangue";
var categoria = Environment.GetEnvironmentVariable("SENSOR_CATEGORIA") ?? "sangue";
var temperaturaTexto = Environment.GetEnvironmentVariable("SENSOR_TEMPERATURA") ?? "5.0";
var temperatura = double.Parse(temperaturaTexto, CultureInfo.InvariantCulture);
var ultimaAtualizacao = DateTimeOffset.Now;
var intervaloSegundos = int.TryParse(Environment.GetEnvironmentVariable("SENSOR_INTERVALO_SEGUNDOS"), out var configurado) && configurado > 0 ? configurado : 300;
var sincronizacao = new object();

_ = Task.Run(async () =>
{
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervaloSegundos));
    while (await timer.WaitForNextTickAsync())
    {
        lock (sincronizacao)
        {
            temperatura = Math.Round(temperatura + (Random.Shared.NextDouble() * 3.0 - 1.5), 2);
            ultimaAtualizacao = DateTimeOffset.Now;
        }
    }
});

app.MapGet("/api/sensor", () => { lock (sincronizacao) return Results.Ok(new
{
    sensor = sensorId,
    ambiente,
    categoria,
    temperatura,
    unidade = "C",
    horario = ultimaAtualizacao
}); });

app.MapPut("/api/sensor/temperatura", (AlterarTemperaturaRequest request) =>
{
    if (double.IsNaN(request.Temperatura) || double.IsInfinity(request.Temperatura))
    {
        return Results.BadRequest(new { erro = "Informe uma temperatura numérica válida." });
    }

    lock (sincronizacao)
    {
        temperatura = request.Temperatura;
        ultimaAtualizacao = DateTimeOffset.Now;
        return Results.Ok(new { sensor = sensorId, ambiente, categoria, temperatura, unidade = "C", horario = ultimaAtualizacao });
    }
});

app.Run();

internal sealed record AlterarTemperaturaRequest(double Temperatura);
