using Inventario.SharedKernel.Application;
using Microsoft.AspNetCore.Diagnostics;

namespace Inventario.Api.Endpoints;

/// <summary>
/// Dos personas guardan lo mismo a la vez y las dos pasan la validación: la base de datos solo deja una.
/// La otra recibe un 409 que se entiende, no un error 500.
/// </summary>
internal sealed class ManejadorErroresBaseDatos : IExceptionHandler
{
    private static readonly AppError Duplicado =
        AppError.Conflict("datos.duplicado", "Ya existe un registro con esos datos. Actualice la pantalla y revise antes de guardar.");

    private static readonly AppError Choque =
        AppError.Conflict("datos.ocupado", "Otra persona está cambiando lo mismo en este momento. Intente de nuevo.");

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var error = exception.EsDuplicado() ? Duplicado : exception.EsChoqueEntreOperaciones() ? Choque : null;
        if (error is null) return false;

        await error.ToProblem().ExecuteAsync(httpContext);
        return true;
    }
}
