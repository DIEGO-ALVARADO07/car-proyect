# Imagen de la API para producción (y para probar el despliegue en local).
# Se construye desde la carpeta backend/:
#   docker build -f infra/api.Dockerfile -t inventario-api backend
# La misma imagen, con el argumento "migrar", pone la base de datos al día y termina.
# La configuración y los secretos llegan por variables de entorno (ver docs/manuales/05-despliegue.md).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY src/ src/
# Dos tareas a la vez: con más, un servidor de 4 GB se queda sin memoria.
RUN dotnet publish src/Api/Inventario.Api.csproj -c Release -o /app -m:2 -nodeReuse:false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
# Npgsql busca la librería de Kerberos (GSSAPI) al conectar; sin ella deja un error en el registro.
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
# Carpeta de los archivos que suben los usuarios (facturas PDF): montar aquí un volumen persistente.
RUN mkdir -p /datos/almacen && chown -R $APP_UID /datos
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Almacenamiento__Ruta=/datos/almacen \
    TZ=America/Bogota
EXPOSE 8080
# Usuario sin privilegios que trae la imagen de .NET.
USER $APP_UID
ENTRYPOINT ["dotnet", "Inventario.Api.dll"]
