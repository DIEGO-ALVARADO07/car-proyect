global using static Inventario.Api.Endpoints.Respuestas;
using Inventario.Plataforma.Domain.Tenants;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;

namespace Inventario.Api.Endpoints;

/// <summary>Las respuestas que comparten todos los endpoints: el resultado del caso de uso convertido en HTTP.</summary>
internal static class Respuestas
{
    /// <summary>200 con el valor (201 si se indica dónde quedó lo creado) o el error como ProblemDetails.</summary>
    public static IResult Responder<T>(Result<T> result, Func<T, string>? ubicacion = null)
    {
        if (!result.IsSuccess) return result.Error!.ToProblem();
        return ubicacion is null ? Results.Ok(result.Value) : Results.Created(ubicacion(result.Value), result.Value);
    }

    /// <summary>204 o el error como ProblemDetails.</summary>
    public static IResult SinContenido(Result result) => result.IsSuccess ? Results.NoContent() : result.Error!.ToProblem();

    /// <summary>El libro de Excel como descarga ("ventas-2026-12-17.xlsx") o el error como ProblemDetails.</summary>
    public static IResult Excel(Result<byte[]> result, string prefijo, TimeProvider clock) =>
        result.IsSuccess ? Excel(result.Value, prefijo, clock) : result.Error!.ToProblem();

    /// <remarks>El nombre lleva la fecha de Colombia: con la hora UTC, lo descargado después de las 7 p. m. diría "mañana".</remarks>
    public static IResult Excel(byte[] libro, string prefijo, TimeProvider clock) =>
        Results.File(libro, Exportacion.TipoExcel, Exportacion.NombreArchivo(prefijo, FechaEmpresa.Local(clock.GetUtcNow(), Tenant.ZonaHorariaPorDefecto)));
}
