using Microsoft.Data.Sqlite;

internal sealed class BancoLeituras(string caminho)
{
    private readonly string conexao = new SqliteConnectionStringBuilder { DataSource = caminho }.ToString();

    public void Inicializar()
    {
        using var db = new SqliteConnection(conexao); db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Leituras (
                Sensor TEXT NOT NULL, Ambiente TEXT NOT NULL, Categoria TEXT NOT NULL,
                Temperatura REAL NOT NULL, Horario TEXT NOT NULL,
                PRIMARY KEY (Sensor, Horario)
            );
            CREATE INDEX IF NOT EXISTS IX_Leituras_Horario ON Leituras(Horario);
            """;
        cmd.ExecuteNonQuery();
    }

    public bool Registrar(LeituraHistorica leitura)
    {
        using var db = new SqliteConnection(conexao); db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT OR IGNORE INTO Leituras (Sensor, Ambiente, Categoria, Temperatura, Horario) VALUES ($sensor, $ambiente, $categoria, $temperatura, $horario)";
        cmd.Parameters.AddWithValue("$sensor", leitura.Sensor);
        cmd.Parameters.AddWithValue("$ambiente", leitura.Ambiente);
        cmd.Parameters.AddWithValue("$categoria", leitura.Categoria);
        cmd.Parameters.AddWithValue("$temperatura", leitura.Temperatura);
        cmd.Parameters.AddWithValue("$horario", leitura.Horario.ToUniversalTime().ToString("O"));
        return cmd.ExecuteNonQuery() == 1;
    }

    public LeituraHistorica[] Consultar(int periodoMinutos)
    {
        using var db = new SqliteConnection(conexao); db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Sensor, Ambiente, Categoria, Temperatura, Horario FROM Leituras WHERE Horario >= $inicio ORDER BY Horario";
        cmd.Parameters.AddWithValue("$inicio", DateTimeOffset.UtcNow.AddMinutes(-periodoMinutos).ToString("O"));
        using var reader = cmd.ExecuteReader();
        var resultado = new List<LeituraHistorica>();
        while (reader.Read()) resultado.Add(new LeituraHistorica(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetDouble(3), DateTimeOffset.Parse(reader.GetString(4))));
        return resultado.ToArray();
    }
}
