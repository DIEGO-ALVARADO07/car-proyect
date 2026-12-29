using Inventario.Notificaciones.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Inventario.IntegrationTests;

/// <summary>D-40: cuánto tiempo se guardan los avisos, los accesos vencidos y la auditoría.</summary>
public sealed class RetencionTests(ApiFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Mantenimiento_BorraLoQuePasoSuPlazoYNadaMas()
    {
        var empresa = await fixture.CrearEmpresaAsync("Repuestos", Ct);
        await using var admin = new NpgsqlConnection(fixture.AdminConnectionString);
        await admin.OpenAsync(Ct);
        // Cada registro se llama por lo que debe pasar con él. "va_" se borra y "queda_" no.
        await EjecutarAsync(admin, $"""
            CREATE TEMP TABLE caso (nombre text PRIMARY KEY, id uuid NOT NULL DEFAULT gen_random_uuid());
            INSERT INTO caso (nombre) VALUES
                ('va_sesion_1'), ('va_sesion_2'), ('va_sesion_3'), ('queda_sesion_reciente'), ('queda_sesion_que_apunta_a_una_vieja'),
                ('va_enlace'), ('queda_enlace'), ('va_auditoria'), ('va_auditoria_plataforma'), ('queda_auditoria'),
                ('va_aviso'), ('va_aviso_sin_envio'), ('queda_aviso'), ('queda_aviso_en_cola'), ('va_envio'), ('va_envio_fallido'),
                ('queda_envio'), ('queda_envio_en_cola');
            CREATE TEMP VIEW datos AS SELECT c.nombre, c.id, u.id AS usuario, u.tenant_id AS empresa
                FROM caso c CROSS JOIN (SELECT * FROM usuarios WHERE tenant_id = '{empresa.TenantId}' LIMIT 1) u;

            INSERT INTO refresh_tokens (id, usuario_id, token_hash, expira_en, revocado_en, reemplazado_por_id, creado_en)
            SELECT d.id, d.usuario, d.id::text, now() - v.hace, now() - v.hace, (SELECT id FROM caso WHERE nombre = v.reemplazo), now() - v.hace - interval '7 days'
              FROM datos d JOIN (VALUES
                ('va_sesion_3', interval '31 days', NULL), ('va_sesion_2', interval '32 days', 'va_sesion_3'), ('va_sesion_1', interval '33 days', 'va_sesion_2'),
                ('queda_sesion_reciente', interval '29 days', NULL), ('queda_sesion_que_apunta_a_una_vieja', interval '1 day', 'va_sesion_3')
              ) v (nombre, hace, reemplazo) USING (nombre) ORDER BY v.hace;

            INSERT INTO tokens_cuenta (id, usuario_id, tipo, token_hash, expira_en, creado_en)
            SELECT id, usuario, 'invitacion', id::text, now() - CASE nombre WHEN 'va_enlace' THEN interval '31 days' ELSE interval '29 days' END, now() - interval '34 days'
              FROM datos WHERE nombre LIKE '%_enlace';

            INSERT INTO auditoria (id, tenant_id, usuario_id, accion, entidad, fecha)
            SELECT id, CASE WHEN nombre <> 'va_auditoria_plataforma' THEN empresa END, usuario, 'crear', 'productos',
                   now() - interval '5 years' + CASE WHEN nombre LIKE 'va%' THEN interval '-1 day' ELSE interval '1 day' END
              FROM datos WHERE nombre LIKE '%_auditoria%';

            INSERT INTO notificaciones (id, tenant_id, usuario_id, evento_codigo, titulo, mensaje, leida, creado_en)
            SELECT id, empresa, usuario, 'VENTA_REGISTRADA', nombre, nombre, false,
                   now() - interval '6 months' + CASE nombre WHEN 'queda_aviso' THEN interval '1 day' ELSE interval '-1 day' END
              FROM datos WHERE nombre LIKE '%_aviso%';

            INSERT INTO envios_notificacion (id, tenant_id, notificacion_id, canal, destino, estado, intentos, programado_para, creado_en)
            SELECT d.id, d.empresa, (SELECT id FROM caso WHERE nombre = v.aviso), 'push', 'x', v.estado, 1, now() - interval '6 months', now() - interval '6 months'
              FROM datos d JOIN (VALUES ('va_envio', 'va_aviso', 'enviado'), ('va_envio_fallido', 'va_aviso', 'fallido'), ('queda_envio', 'queda_aviso', 'enviado'),
                ('queda_envio_en_cola', 'queda_aviso_en_cola', 'pendiente')) v (nombre, aviso, estado) USING (nombre);
            """);

        var planificador = fixture.Servicios.GetRequiredService<PlanificadorTareas>();
        await planificador.EjecutarMantenimientoAsync(Ct);
        await planificador.EjecutarMantenimientoAsync(Ct); // repetirlo no cambia nada

        var quedan = new List<string>();
        await using (var cmd = new NpgsqlCommand("""
            SELECT c.nombre FROM caso c
             WHERE c.id IN (SELECT id FROM refresh_tokens UNION ALL SELECT id FROM tokens_cuenta UNION ALL SELECT id FROM auditoria
                            UNION ALL SELECT id FROM notificaciones UNION ALL SELECT id FROM envios_notificacion)
             ORDER BY c.nombre
            """, admin))
        await using (var lector = await cmd.ExecuteReaderAsync(Ct))
            while (await lector.ReadAsync(Ct)) quedan.Add(lector.GetString(0));
        Assert.Equal(["queda_auditoria", "queda_aviso", "queda_aviso_en_cola", "queda_enlace", "queda_envio", "queda_envio_en_cola",
            "queda_sesion_que_apunta_a_una_vieja", "queda_sesion_reciente"], quedan.Order(StringComparer.Ordinal));
    }

    /// <summary>Ni con un error de programación ni con la API tomada se borra la historia reciente.</summary>
    [Theory]
    [InlineData("auditoria")]
    [InlineData("notificaciones")]
    [InlineData("envios_notificacion")]
    [InlineData("refresh_tokens")]
    [InlineData("tokens_cuenta")]
    [InlineData("importaciones_inventario")]
    [InlineData("importacion_filas")]
    [InlineData("importacion_productos_eliminados")]
    public async Task LaApi_NoPuedeBorrarPorSuCuenta(string tabla)
    {
        await using var app = new NpgsqlConnection(fixture.AppConnectionString);
        await app.OpenAsync(Ct);

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(app, $"DELETE FROM {tabla}"));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    private static async Task EjecutarAsync(NpgsqlConnection conexion, string sql)
    {
#pragma warning disable CA2100 // SQL fijo de la prueba; solo intercala el id de la empresa o el nombre de la tabla.
        await using var cmd = new NpgsqlCommand(sql, conexion);
#pragma warning restore CA2100
        await cmd.ExecuteNonQueryAsync(Ct);
    }
}
