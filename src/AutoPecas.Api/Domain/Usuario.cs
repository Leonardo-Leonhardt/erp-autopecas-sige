namespace AutoPecas.Api.Domain;

/// <summary>
/// Perfis de acesso. Gestor administra tudo; Vendedor opera vendas e consulta estoque.
/// Vendedor vem primeiro de propósito: se o campo faltar num JSON, o padrão é o perfil de menor privilégio.
/// </summary>
public enum PerfilUsuario { Vendedor, Gestor }

public class Usuario
{
    public int Id { get; set; }

    /// <summary>Nome exibido e gravado nas vendas e movimentações (ex.: "Juliana S.").</summary>
    public string Nome { get; set; } = "";

    /// <summary>Identificador de acesso, sempre em minúsculas e único.</summary>
    public string Login { get; set; } = "";

    /// <summary>Hash PBKDF2 com salt (nunca a senha em texto puro). Veja <c>SenhaHasher</c>.</summary>
    public string SenhaHash { get; set; } = "";

    public PerfilUsuario Perfil { get; set; }
    public bool Ativo { get; set; } = true;

    /// <summary>Senha provisória: o usuário só consegue usar o sistema depois de trocá-la.</summary>
    public bool TrocarSenha { get; set; }

    /// <summary>Muda a cada troca ou redefinição de senha e derruba as sessões abertas.</summary>
    public string Carimbo { get; set; } = Guid.NewGuid().ToString("N");

    public int FalhasLogin { get; set; }
    public DateTime? BloqueadoAte { get; set; }
    public DateTime CriadoEm { get; set; }
    public DateTime? UltimoAcesso { get; set; }
}
