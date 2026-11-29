using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;

internal sealed class BancoUsuarios(string caminho)
{
    private readonly string conexao = new SqliteConnectionStringBuilder { DataSource = caminho }.ToString();
    private readonly PasswordHasher<string> hasher = new();

    public void Inicializar()
    {
        using var db = new SqliteConnection(conexao); db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "CREATE TABLE IF NOT EXISTS Usuarios (Cracha TEXT PRIMARY KEY, SenhaHash TEXT NOT NULL, Categoria TEXT NOT NULL)";
        cmd.ExecuteNonQuery();
    }

    public void Cadastrar(string cracha, string senha, string categoria)
    {
        categoria = categoria.Trim().ToLowerInvariant();
        if (cracha.Length != 7 || cracha.Any(c => c < '0' || c > '9')) throw new ArgumentException("O crachá deve conter exatamente 7 dígitos.");
        if (senha.Length != 5) throw new ArgumentException("A senha deve conter exatamente 5 caracteres.");
        if (categoria is not ("recepcao" or "laboratorio" or "administrativo")) throw new ArgumentException("Categoria inválida.");
        using var db = new SqliteConnection(conexao); db.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "INSERT INTO Usuarios (Cracha, SenhaHash, Categoria) VALUES ($cracha, $senha, $categoria)";
        cmd.Parameters.AddWithValue("$cracha", cracha); cmd.Parameters.AddWithValue("$senha", hasher.HashPassword(cracha, senha)); cmd.Parameters.AddWithValue("$categoria", categoria);
        cmd.ExecuteNonQuery();
    }

    public (string Cracha, string Categoria)? Autenticar(string? cracha, string? senha)
    {
        if (cracha is null || senha is null) return null;
        using var db = new SqliteConnection(conexao); db.Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT SenhaHash, Categoria FROM Usuarios WHERE Cracha = $cracha"; cmd.Parameters.AddWithValue("$cracha", cracha);
        using var leitor = cmd.ExecuteReader();
        if (!leitor.Read() || hasher.VerifyHashedPassword(cracha, leitor.GetString(0), senha) == PasswordVerificationResult.Failed) return null;
        return (cracha, leitor.GetString(1));
    }
}
