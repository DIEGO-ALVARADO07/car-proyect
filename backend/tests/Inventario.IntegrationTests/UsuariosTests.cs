using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>RF-PLT-05, 08 y 17: el Dueño administra usuarios; invitación y recuperación de contraseña por correo.</summary>
public sealed partial class UsuariosTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Clave = "ClaveNueva123";

    [Fact]
    public async Task Invitacion_ElVendedorCreaSuContrasenaConUnEnlaceDeUnSoloUso()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);

        var roles = await dueno.SeccionAsync<List<RolPruebaDto>>("/api/v1/usuarios/gestion", "roles", Ct);
        Assert.Contains(roles!, r => r.Codigo == "VENDEDOR" && r.Permisos.Contains("ventas.registrar") && !r.Permisos.Contains("productos.ver_costos"));

        var email = Correo("vendedor");
        var creado = await CrearAsync(dueno, email, "vendedor");
        Assert.Equal(("invitado", "VENDEDOR", true, (string?)null), (creado.Usuario.Estado, creado.Usuario.Rol, creado.CorreoEnviado, creado.EnlaceInvitacion));

        // Antes de activar no puede entrar. El correo trae el enlace.
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(email, Clave)).StatusCode);
        var correo = Assert.Single(fixture.Correos.A(email));
        Assert.Contains("crea tu contraseña", correo.Asunto, StringComparison.Ordinal);
        var token = TokenDe(correo.Texto);

        var debil = await Anonimo().PostAsJsonAsync("/api/v1/auth/activar", new { token, password = "corta" }, Ct);
        await AssertProblemaAsync(debil, HttpStatusCode.BadRequest, "auth.password_debil");
        var activada = await Anonimo().PostAsJsonAsync("/api/v1/auth/activar", new { token, password = Clave }, Ct);
        Assert.Equal(HttpStatusCode.OK, activada.StatusCode);
        Assert.False(string.IsNullOrEmpty((await activada.Content.ReadFromJsonAsync<Tokens>(Ct))!.AccessToken));

        // Un solo uso.
        var otraVez = await Anonimo().PostAsJsonAsync("/api/v1/auth/activar", new { token, password = Clave }, Ct);
        await AssertProblemaAsync(otraVez, HttpStatusCode.BadRequest, "auth.enlace_invalido");

        using var vendedor = await ClienteAsync(email, Clave);
        Assert.Equal(HttpStatusCode.Forbidden, (await vendedor.GetAsync("/api/v1/usuarios", Ct)).StatusCode);
        var lista = await dueno.GetFromJsonAsync<List<UsuarioPruebaDto>>("/api/v1/usuarios", Ct);
        Assert.Equal("activo", lista!.Single(u => u.Email == email).Estado);
    }

    [Fact]
    public async Task Reenvio_AnulaElEnlaceAnteriorYSinCorreoDevuelveElEnlace()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);

        var email = Correo("reenvio");
        var creado = await CrearAsync(dueno, email, "vendedor");
        var primero = TokenDe(fixture.Correos.A(email)[0].Texto);
        var reenvio = await dueno.PostAsync($"/api/v1/usuarios/{creado.Usuario.Id}/invitacion", null, Ct);
        Assert.Equal(HttpStatusCode.OK, reenvio.StatusCode);
        var segundo = TokenDe(fixture.Correos.A(email)[1].Texto);

        await AssertProblemaAsync(await Anonimo().PostAsJsonAsync("/api/v1/auth/activar", new { token = primero, password = Clave }, Ct),
            HttpStatusCode.BadRequest, "auth.enlace_invalido");
        Assert.Equal(HttpStatusCode.OK, (await Anonimo().PostAsJsonAsync("/api/v1/auth/activar", new { token = segundo, password = Clave }, Ct)).StatusCode);
        await AssertProblemaAsync(await dueno.PostAsync($"/api/v1/usuarios/{creado.Usuario.Id}/invitacion", null, Ct),
            HttpStatusCode.Conflict, "usuarios.no_invitado");

        // Si el correo no sale, el Dueño recibe el enlace para entregarlo por otro medio.
        var sinCorreo = await CrearAsync(dueno, $"falla.{Guid.NewGuid():N}@pruebas.test", "vendedor");
        Assert.False(sinCorreo.CorreoEnviado);
        var token = TokenDe(sinCorreo.EnlaceInvitacion!);
        Assert.Equal(HttpStatusCode.OK, (await Anonimo().PostAsJsonAsync("/api/v1/auth/activar", new { token, password = Clave }, Ct)).StatusCode);
    }

    [Fact]
    public async Task Reglas_CorreoUnicoTopeDelPlanYSiempreUnDueno()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var otra = await fixture.CrearEmpresaAsync("Otra", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);

        // El correo es único en toda la plataforma, aunque sea de otra empresa.
        await AssertProblemaAsync(await PostUsuarioAsync(dueno, otra.DuenoEmail, "vendedor"), HttpStatusCode.Conflict, "usuarios.correo_en_uso");
        await AssertProblemaAsync(await PostUsuarioAsync(dueno, Correo("rol"), "cajero"), HttpStatusCode.BadRequest, "usuarios.rol_invalido");

        // Plan Básico: 3 usuarios (el Dueño y dos más).
        var vendedor = await CrearYActivarAsync(dueno, Correo("uno"), "vendedor");
        await CrearAsync(dueno, Correo("dos"), "vendedor");
        await AssertProblemaAsync(await PostUsuarioAsync(dueno, Correo("tres"), "vendedor"), HttpStatusCode.Conflict, "usuarios.tope_plan");

        // Nadie se bloquea ni se cambia el rol a sí mismo; siempre queda un Dueño activo.
        var yo = (await dueno.GetFromJsonAsync<List<UsuarioPruebaDto>>("/api/v1/usuarios", Ct))!.Single(u => u.Email == empresa.DuenoEmail);
        await AssertProblemaAsync(await dueno.PostAsync($"/api/v1/usuarios/{yo.Id}/bloquear", null, Ct), HttpStatusCode.Conflict, "usuarios.propio");
        await AssertProblemaAsync(await dueno.PutAsJsonAsync($"/api/v1/usuarios/{yo.Id}", new { nombre = yo.Nombre, rol = "vendedor" }, Ct),
            HttpStatusCode.Conflict, "usuarios.propio");

        // Bloquear cierra sus sesiones; desbloquear le devuelve el acceso.
        var sesion = (await (await LoginAsync(vendedor.Email, Clave)).Content.ReadFromJsonAsync<Tokens>(Ct))!;
        var bloqueado = await dueno.PostAsync($"/api/v1/usuarios/{vendedor.Id}/bloquear", null, Ct);
        Assert.Equal("bloqueado", (await bloqueado.Content.ReadFromJsonAsync<UsuarioPruebaDto>(Ct))!.Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(vendedor.Email, Clave)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Anonimo().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = sesion.RefreshToken }, Ct)).StatusCode);
        await dueno.PostAsync($"/api/v1/usuarios/{vendedor.Id}/desbloquear", null, Ct);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(vendedor.Email, Clave)).StatusCode);

        // Con otro Dueño activo, el primero sí puede pasar a vendedor (lo cambia el otro Dueño).
        var promovido = await dueno.PutAsJsonAsync($"/api/v1/usuarios/{vendedor.Id}", new { nombre = "Nuevo Dueño", rol = "dueno" }, Ct);
        Assert.Equal("DUENO", (await promovido.Content.ReadFromJsonAsync<UsuarioPruebaDto>(Ct))!.Rol);
        using var segundoDueno = await ClienteAsync(vendedor.Email, Clave);
        var degradado = await segundoDueno.PutAsJsonAsync($"/api/v1/usuarios/{yo.Id}", new { nombre = yo.Nombre, rol = "vendedor" }, Ct);
        Assert.Equal(HttpStatusCode.OK, degradado.StatusCode);
        await AssertProblemaAsync(await segundoDueno.PostAsync($"/api/v1/usuarios/{vendedor.Id}/bloquear", null, Ct),
            HttpStatusCode.Conflict, "usuarios.propio");
    }

    [Fact]
    public async Task Recuperacion_EnlaceDeUnaHoraYCierraLasSesiones()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        var vendedor = await CrearYActivarAsync(dueno, Correo("olvido"), "vendedor");
        var sesion = (await (await LoginAsync(vendedor.Email, Clave)).Content.ReadFromJsonAsync<Tokens>(Ct))!;

        // Siempre responde igual: no revela qué correos existen.
        Assert.Equal(HttpStatusCode.NoContent, (await Anonimo().PostAsJsonAsync("/api/v1/auth/recuperar", new { email = Correo("nadie") }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Anonimo().PostAsJsonAsync("/api/v1/auth/recuperar", new { email = vendedor.Email.ToUpperInvariant() }, Ct)).StatusCode);
        var correo = fixture.Correos.A(vendedor.Email)[^1];
        Assert.Equal("Restablece tu contraseña", correo.Asunto);
        Assert.Contains("/restablecer-contrasena?token=", correo.Html, StringComparison.Ordinal);
        var token = TokenDe(correo.Texto);

        const string nueva = "OtraClave456";
        Assert.Equal(HttpStatusCode.NoContent, (await Anonimo().PostAsJsonAsync("/api/v1/auth/restablecer", new { token, password = nueva }, Ct)).StatusCode);
        await AssertProblemaAsync(await Anonimo().PostAsJsonAsync("/api/v1/auth/restablecer", new { token, password = nueva }, Ct),
            HttpStatusCode.BadRequest, "auth.enlace_invalido");
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(vendedor.Email, Clave)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Anonimo().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = sesion.RefreshToken }, Ct)).StatusCode);

        // Cambiar la contraseña conociendo la actual.
        using var conSesion = await ClienteAsync(vendedor.Email, nueva);
        await AssertProblemaAsync(await conSesion.PostAsJsonAsync("/api/v1/auth/cambiar-password", new { passwordActual = "mala1234", passwordNueva = Clave }, Ct),
            HttpStatusCode.BadRequest, "auth.password_actual");
        Assert.Equal(HttpStatusCode.NoContent,
            (await conSesion.PostAsJsonAsync("/api/v1/auth/cambiar-password", new { passwordActual = nueva, passwordNueva = Clave }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(vendedor.Email, Clave)).StatusCode);
    }

    [Fact]
    public async Task Sucursales_ElVendedorSoloAbreCajaEnLasQueTieneAsignadas()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        var otra = await fixture.CrearEmpresaAsync("Otra", Ct);
        using var dueno = await ClienteAsync(empresa.DuenoEmail, empresa.DuenoPassword);
        var norte = await CrearSucursalAsync(empresa.TenantId, "Norte");

        await AssertProblemaAsync(await dueno.PostAsJsonAsync("/api/v1/usuarios",
                new { nombre = "X", email = Correo("ajena"), rol = "vendedor", sucursales = new[] { otra.SucursalId } }, Ct),
            HttpStatusCode.BadRequest, "usuarios.sucursal_invalida");

        var vendedor = await CrearYActivarAsync(dueno, Correo("norte"), "vendedor", [norte]);
        Assert.Equal([norte], vendedor.Sucursales);
        using var cliente = await ClienteAsync(vendedor.Email, Clave);

        var principal = await cliente.PostAsJsonAsync("/api/v1/caja/sesiones", new { sucursalId = empresa.SucursalId, montoApertura = 0m }, Ct);
        await AssertProblemaAsync(principal, HttpStatusCode.Forbidden, "caja.sucursal_no_asignada");
        var abierta = await cliente.PostAsJsonAsync("/api/v1/caja/sesiones", new { montoApertura = 0m }, Ct);
        Assert.Equal(HttpStatusCode.Created, abierta.StatusCode);
        Assert.Equal(norte, (await abierta.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("sucursalId").GetGuid());
    }

    // ---------- Ayudas ----------

    private static string Correo(string prefijo) => $"{prefijo}.{Guid.NewGuid():N}@pruebas.test";

    private HttpClient Anonimo() => fixture.CrearCliente();

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email, password }, Ct);

    private async Task<HttpClient> ClienteAsync(string email, string password) =>
        fixture.CrearCliente((await fixture.LoginAsync(email, password, Ct)).AccessToken);

    private static Task<HttpResponseMessage> PostUsuarioAsync(HttpClient dueno, string email, string rol, Guid[]? sucursales = null) =>
        dueno.PostAsJsonAsync("/api/v1/usuarios", new { nombre = "Usuario de prueba", email, telefono = "3001234567", rol, sucursales }, Ct);

    private static async Task<InvitacionPruebaDto> CrearAsync(HttpClient dueno, string email, string rol, Guid[]? sucursales = null)
    {
        var response = await PostUsuarioAsync(dueno, email, rol, sucursales);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<InvitacionPruebaDto>(Ct))!;
    }

    private async Task<UsuarioPruebaDto> CrearYActivarAsync(HttpClient dueno, string email, string rol, Guid[]? sucursales = null)
    {
        var creado = await CrearAsync(dueno, email, rol, sucursales);
        var token = TokenDe(fixture.Correos.A(email)[^1].Texto);
        Assert.Equal(HttpStatusCode.OK, (await Anonimo().PostAsJsonAsync("/api/v1/auth/activar", new { token, password = Clave }, Ct)).StatusCode);
        return creado.Usuario;
    }

    private static string TokenDe(string texto) => Uri.UnescapeDataString(EnlaceToken().Match(texto).Groups[1].Value);

    [GeneratedRegex(@"token=([^\s""<]+)")]
    private static partial Regex EnlaceToken();

    private async Task<Guid> CrearSucursalAsync(Guid tenantId, string nombre)
    {
        // Crear sucursales desde la API llega después (RF-PLT-06).
        var id = Guid.CreateVersion7();
        await using var conn = new NpgsqlConnection(fixture.AdminConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO sucursales (id, tenant_id, nombre, es_principal, activa, creado_en) VALUES (@id, @t, @n, false, true, now())", conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("t", tenantId);
        cmd.Parameters.AddWithValue("n", nombre);
        await cmd.ExecuteNonQueryAsync(Ct);
        return id;
    }

    private static async Task AssertProblemaAsync(HttpResponseMessage response, HttpStatusCode estado, string codigo)
    {
        var cuerpo = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == estado, $"{response.StatusCode}: {cuerpo}");
        Assert.Equal(codigo, JsonDocument.Parse(cuerpo).RootElement.GetProperty("code").GetString());
    }
}

// DTOs de prueba: solo las propiedades que las pruebas leen.

public sealed record RolPruebaDto(Guid Id, string Codigo, string Nombre, List<string> Permisos);

public sealed record UsuarioPruebaDto(Guid Id, string Nombre, string Email, string Estado, string Rol, List<Guid> Sucursales);

public sealed record InvitacionPruebaDto(UsuarioPruebaDto Usuario, bool CorreoEnviado, string? EnlaceInvitacion);
