using Inventario.Cartera.Domain;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Cartera.Application;

/// <summary>
/// RF-CAR-27 a 30, RN-11 y RN-22: recordatorio informativo de pago al cliente por WhatsApp, si el
/// Dueño los activó en la política y el cliente autorizó el canal.
/// <list type="bullet">
/// <item>Preventivo N días antes del vencimiento (2 por defecto) y otro el día del vencimiento.</item>
/// <item>En mora, como máximo uno cada N días (7 por defecto) y nunca si ya hubo un contacto esa semana
/// por cualquier canal: se espera a que pase.</item>
/// <item>A una persona, máximo un mensaje al día aunque tenga varios créditos, y ninguno si esa semana ya se
/// le contactó por otro canal (Ley 2300, art. 3). El preventivo y el del vencimiento son de ese día: si no
/// pueden salir, quedan omitidos.</item>
/// <item>Solo de lunes a viernes de 7 a. m. a 7 p. m. y sábados de 8 a. m. a 3 p. m. (hora de la
/// empresa); fuera de esa franja la tarea espera. Un preventivo o el del vencimiento que cae en
/// domingo o festivo se omite con el motivo; el de mora sale el siguiente día hábil.</item>
/// </list>
/// Uno por crédito, tipo y día. Lo que no sale queda omitido con su motivo (RF-CAR-29); lo que sale
/// deja una gestión de cobro automática (RF-CAR-30). Un error temporal se reintenta en la siguiente corrida.
/// </summary>
public sealed class RecordatoriosDeCobro(
    ICarteraDbContext db, IUnidadDeTrabajo unidad, IWhatsAppClientes whatsapp, ContextoTrabajo trabajo, TimeProvider clock)
    : ITareaProgramada
{
    public string Nombre => "cartera.recordatorios_cobro";

    public async Task EjecutarAsync(DateOnly hoy, CancellationToken ct)
    {
        var politica = await db.Politicas.AsNoTracking().FirstOrDefaultAsync(ct);
        if (politica is not { RecordatorioWhatsappActivo: true }) return;

        var empresa = await db.Empresas.Where(e => e.Id == politica.TenantId)
            .Select(e => new { e.NombreComercial, e.ZonaHoraria }).FirstAsync(ct);
        var ahora = (trabajo.Ahora ?? clock.GetUtcNow()).ToUniversalTime();
        var festivo = await ContextoCartera.EsFestivoAsync(db, hoy, ct);
        var diaPermitido = HorarioCobro.DiaPermitido(hoy, festivo);
        if (diaPermitido && !HorarioCobro.Permitido(FechaEmpresa.Local(ahora, empresa.ZonaHoraria).DateTime, festivo)) return;

        var candidatos = await CandidatosAsync(politica, hoy, ct);
        if (candidatos.Count == 0) return;

        var creditoIds = candidatos.Select(c => c.Credito.Id).ToList();
        var clienteIds = candidatos.Select(c => c.Credito.ClienteId).Distinct().ToList();
        var clientes = await db.Clientes.Where(c => clienteIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var deHoy = await db.Recordatorios.Where(r => creditoIds.Contains(r.CreditoId) && r.Fecha == hoy).ToListAsync(ct);

        // Primero lo que solo sirve hoy; la mora puede esperar. Entre las moras de una persona, el crédito que
        // lleva más tiempo sin recordatorio: así ninguno se queda siempre atrás.
        var ultimoEnviado = await db.Recordatorios.AsNoTracking()
            .Where(r => creditoIds.Contains(r.CreditoId) && r.Tipo == TipoRecordatorio.Mora && r.EnviadoEn != null)
            .GroupBy(r => r.CreditoId).Select(g => new { g.Key, Fecha = g.Max(r => r.Fecha) })
            .ToDictionaryAsync(g => g.Key, g => g.Fecha, ct);
        candidatos = [.. candidatos
            .OrderBy(c => c.Tipo switch { TipoRecordatorio.DiaVencimiento => 0, TipoRecordatorio.Preventivo => 1, _ => 2 })
            .ThenBy(c => ultimoEnviado.GetValueOrDefault(c.Credito.Id)).ThenBy(c => c.Cuota.FechaVencimiento).ThenBy(c => c.Credito.Id)];

        // En mora: como máximo uno cada N días (cualquiera que se haya decidido, enviado u omitido).
        var desdeMora = hoy.AddDays(1 - politica.RecordarMoraCadaDias);
        var moraReciente = (await db.Recordatorios.AsNoTracking()
            .Where(r => creditoIds.Contains(r.CreditoId) && r.Tipo == TipoRecordatorio.Mora && r.Fecha >= desdeMora && r.Fecha < hoy)
            .Select(r => r.CreditoId).ToListAsync(ct)).ToHashSet();

        // RN-11 (Ley 2300): los contactos de la semana, manuales y automáticos, y los que salgan en esta corrida.
        var previos = (await ContactosRecientes.DeClientesAsync(db, clienteIds, ahora, empresa.ZonaHoraria, ct))
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var (credito, cuota, tipo) in candidatos)
        {
            var recordatorio = deHoy.FirstOrDefault(r => r.CreditoId == credito.Id && r.Tipo == tipo);
            var contactos = previos.GetValueOrDefault(credito.ClienteId) ?? [];
            var limite = LimiteContactos.Evaluar(contactos, CanalGestion.Whatsapp, hoy);
            // Los dos primeros avisan antes de deber: el tope de uno por semana por WhatsApp es solo para la mora.
            if (tipo != TipoRecordatorio.Mora && limite == LimiteContacto.MismoCanalEstaSemana) limite = LimiteContacto.Ninguno;
            if (recordatorio is null)
            {
                if (tipo == TipoRecordatorio.Mora && (moraReciente.Contains(credito.Id) || !diaPermitido)) continue;

                var cliente = clientes.GetValueOrDefault(credito.ClienteId);
                var destino = cliente is { AutorizaWhatsapp: true } ? Telefonos.E164(cliente.Whatsapp) : null;
                if (tipo == TipoRecordatorio.Mora && destino is not null && limite != LimiteContacto.Ninguno) continue;

                recordatorio = RecordatorioCobro.Crear(credito, cuota, tipo, hoy, destino,
                    Mensaje(tipo, cliente?.Nombre, empresa.NombreComercial, cuota, credito.Saldo, hoy), ahora);
                if (!diaPermitido)
                {
                    recordatorio.Omitir(festivo ? MotivoOmision.Festivo : MotivoOmision.FueraHorario,
                        festivo ? "Ese día es festivo (Ley 2300)." : "Los domingos no se envían recordatorios (Ley 2300).", ahora);
                }
                else if (destino is null)
                {
                    recordatorio.Omitir(MotivoOmision.SinAutorizacion, "El cliente no autorizó WhatsApp o no tiene un número válido.", ahora);
                }
                else if (limite != LimiteContacto.Ninguno)
                {
                    recordatorio.Omitir(MotivoOmision.YaContactadoSemana,
                        ContactosRecientes.Texto(limite, contactos, CanalGestion.Whatsapp, hoy), ahora);
                }

                if (!await GuardarNuevoAsync(recordatorio, ct)) continue;
            }

            if (!diaPermitido || !recordatorio.PuedeEnviarse) continue;
            if (limite != LimiteContacto.Ninguno)
            {
                // Falló hace un rato y, mientras se reintentaba, alguien contactó al cliente.
                recordatorio.Omitir(MotivoOmision.YaContactadoSemana,
                    ContactosRecientes.Texto(limite, contactos, CanalGestion.Whatsapp, hoy), ahora);
                await db.SaveChangesAsync(ct);
                continue;
            }

            await EnviarAsync(recordatorio, credito, cuota, tipo, empresa.NombreComercial, ahora, ct);
            if (recordatorio.Estado == EstadoRecordatorio.Enviado)
                previos[credito.ClienteId] = [.. contactos, new ContactoPrevio(CanalGestion.Whatsapp, hoy)];
        }
    }

    private async Task<List<(Credito Credito, CuotaCredito Cuota, TipoRecordatorio Tipo)>> CandidatosAsync(
        PoliticaCredito politica, DateOnly hoy, CancellationToken ct)
    {
        var creditos = await db.Creditos.AsNoTracking().Include(c => c.Cuotas)
            .Where(c => (c.Estado == EstadoCredito.AlDia || c.Estado == EstadoCredito.Vencido) && c.Cuotas.Any(q => q.Estado != EstadoCuota.Pagada))
            .ToListAsync(ct);

        var candidatos = new List<(Credito, CuotaCredito, TipoRecordatorio)>();
        foreach (var credito in creditos)
        {
            var pendientes = credito.Cuotas.Where(q => q.Pendiente > 0).OrderBy(q => q.Numero).ToList();
            if (pendientes.FirstOrDefault(q => q.FechaVencimiento < hoy) is { } vencida)
            {
                candidatos.Add((credito, vencida, TipoRecordatorio.Mora));
                continue;
            }
            if (pendientes.FirstOrDefault() is not { } proxima) continue;
            if (politica.DiasRecordatorioPrevio > 0 && proxima.FechaVencimiento == hoy.AddDays(politica.DiasRecordatorioPrevio))
                candidatos.Add((credito, proxima, TipoRecordatorio.Preventivo));
            else if (politica.RecordarDiaVencimiento && proxima.FechaVencimiento == hoy)
                candidatos.Add((credito, proxima, TipoRecordatorio.DiaVencimiento));
        }
        return candidatos;
    }

    /// <summary>Otro proceso pudo crear el mismo recordatorio (mismo crédito, tipo y día): entonces no se repite.</summary>
    private async Task<bool> GuardarNuevoAsync(RecordatorioCobro recordatorio, CancellationToken ct)
    {
        try
        {
            await unidad.EjecutarAsync(async t =>
            {
                db.Recordatorios.Add(recordatorio);
                await db.SaveChangesAsync(t);
                return Result.Success(true);
            }, ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.EsDuplicado())
        {
            return false;
        }
    }

    private async Task EnviarAsync(
        RecordatorioCobro recordatorio, Credito credito, CuotaCredito cuota, TipoRecordatorio tipo, string negocio, DateTimeOffset ahora,
        CancellationToken ct)
    {
        await unidad.EjecutarAsync(async t =>
        {
            var respuesta = await whatsapp.EnviarAsync(
                new MensajeWhatsAppCliente(recordatorio.Destino!, negocio, recordatorio.Mensaje, $"recordatorio:{recordatorio.Id:N}"), t);
            switch (respuesta.Estado)
            {
                case EstadoRespuestaWhatsApp.Enviado:
                    var gestion = GestionCobro.RegistrarAutomatica(credito,
                        $"Recordatorio automático por WhatsApp ({TipoTexto(tipo)}): cuota {cuota.Numero} por {Formato.Pesos(cuota.Pendiente)}.", ahora);
                    db.Gestiones.Add(gestion);
                    recordatorio.Enviado(respuesta.MensajeId, respuesta.CostoUsd, gestion.Id, ahora);
                    break;
                case EstadoRespuestaWhatsApp.SinConfigurar:
                    recordatorio.Omitir(MotivoOmision.SinConfigurar, respuesta.Detalle, ahora);
                    break;
                case EstadoRespuestaWhatsApp.SinCupo:
                    recordatorio.Omitir(MotivoOmision.TopeWhatsapp, respuesta.Detalle, ahora);
                    break;
                default:
                    recordatorio.Fallo(respuesta.Detalle, respuesta.Estado == EstadoRespuestaWhatsApp.FalloTemporal, ahora);
                    break;
            }
            await db.SaveChangesAsync(t);
            return Result.Success(true);
        }, ct);
    }

    /// <summary>RF-CAR-28: negocio, valor de la cuota, fecha y saldo; sin links ni botones de pago.</summary>
    public static string Mensaje(TipoRecordatorio tipo, string? cliente, string negocio, CuotaCredito cuota, decimal saldo, DateOnly hoy)
    {
        ArgumentNullException.ThrowIfNull(cuota);
        var saludo = string.IsNullOrWhiteSpace(cliente) ? "Hola." : $"Hola, {cliente}.";
        var valor = Formato.Pesos(cuota.Pendiente);
        var fecha = Formato.Fecha(cuota.FechaVencimiento);
        var detalle = tipo switch
        {
            TipoRecordatorio.Preventivo => $"la cuota {cuota.Numero} de tu crédito, por {valor}, vence el {fecha} (en {cuota.FechaVencimiento.DayNumber - hoy.DayNumber} días).",
            TipoRecordatorio.DiaVencimiento => $"la cuota {cuota.Numero} de tu crédito, por {valor}, vence hoy {fecha}.",
            _ => $"la cuota {cuota.Numero} de tu crédito venció el {fecha} y tiene pendientes {valor}.",
        };
        return $"{saludo} {negocio} te recuerda que {detalle} Saldo del crédito: {Formato.Pesos(saldo)}. "
            + "Si ya pagaste, ignora este mensaje. Responde BAJA si no quieres recibir más recordatorios.";
    }

    private static string TipoTexto(TipoRecordatorio tipo) => tipo switch
    {
        TipoRecordatorio.Preventivo => "antes del vencimiento",
        TipoRecordatorio.DiaVencimiento => "día del vencimiento",
        _ => "mora",
    };
}

/// <summary>RF-CAR-29: estado de entrega de los recordatorios a clientes (webhook de Twilio).</summary>
public sealed class EstadoWhatsAppRecordatorios(ICarteraDbContext db, ITenantContext tenant, TimeProvider clock) : IEstadoWhatsApp
{
    public async Task<bool> ActualizarAsync(string mensajeId, EntregaWhatsApp estado, string? detalleError, CancellationToken ct)
    {
        using var sistema = tenant.ElevarAccesoSistema();
        var recordatorio = await db.Recordatorios.FirstOrDefaultAsync(r => r.ProveedorMensajeId == mensajeId, ct);
        if (recordatorio is null) return false;

        var nuevo = estado switch
        {
            EntregaWhatsApp.Entregado => EstadoRecordatorio.Entregado,
            EntregaWhatsApp.Leido => EstadoRecordatorio.Leido,
            EntregaWhatsApp.Fallido => EstadoRecordatorio.Fallido,
            _ => EstadoRecordatorio.Enviado,
        };
        recordatorio.ActualizarEntrega(nuevo, detalleError, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return true;
    }
}

public sealed record RecordatorioDto(
    Guid Id, TipoRecordatorio Tipo, DateOnly Fecha, string? Destino, string Mensaje, EstadoRecordatorio Estado, MotivoOmision? MotivoOmision,
    int Intentos, string? Error, string? ProveedorMensajeId, decimal? CostoUsd, DateTimeOffset? EnviadoEn, Guid? GestionCobroId);
