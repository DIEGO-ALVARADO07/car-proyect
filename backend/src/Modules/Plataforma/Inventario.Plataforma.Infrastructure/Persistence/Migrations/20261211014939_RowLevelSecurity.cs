using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventario.Plataforma.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Segunda capa de aislamiento entre empresas: Row Level Security en PostgreSQL.
    /// La API se conecta como inventario_app (sin privilegios); el interceptor RlsSessionInterceptor
    /// fija app.tenant_id y app.bypass_rls en cada conexión. El administrador (dueño de las tablas,
    /// usado solo para migraciones) no está sujeto a estas políticas.
    /// </summary>
    public partial class RowLevelSecurity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Usuario de la aplicación. Si no existe se crea SIN login; la contraseña la define
            // infra/postgres-init (desarrollo) o el administrador del servidor (producción).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'inventario_app') THEN
                        CREATE ROLE inventario_app NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
                    END IF;
                END $$;
                """);

            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION app_tenant_actual() RETURNS uuid
                LANGUAGE sql STABLE AS $$
                    SELECT nullif(current_setting('app.tenant_id', true), '')::uuid
                $$;

                CREATE OR REPLACE FUNCTION app_es_bypass() RETURNS boolean
                LANGUAGE sql STABLE AS $$
                    SELECT coalesce(current_setting('app.bypass_rls', true), 'off') = 'on'
                $$;
                """);

            // Tablas de empresa: cada fila solo es visible y modificable para su empresa.
            foreach (var tabla in new[] { "sucursales", "usuarios" })
            {
                migrationBuilder.Sql($"""
                    ALTER TABLE {tabla} ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY p_tenant ON {tabla}
                        USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                        WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                    """);
            }

            // Empresas: cada una lee solo su registro; crear o cambiar empresas es del Super Admin.
            migrationBuilder.Sql("""
                ALTER TABLE tenants ENABLE ROW LEVEL SECURITY;
                CREATE POLICY p_tenant ON tenants
                    USING      (app_es_bypass() OR id = app_tenant_actual())
                    WITH CHECK (app_es_bypass());
                """);

            // Roles: los del sistema (tenant_id NULL) los leen todos; solo se modifican los propios.
            migrationBuilder.Sql("""
                ALTER TABLE roles ENABLE ROW LEVEL SECURITY;
                CREATE POLICY p_roles_lectura ON roles FOR SELECT
                    USING (app_es_bypass() OR tenant_id IS NULL OR tenant_id = app_tenant_actual());
                CREATE POLICY p_roles_escritura ON roles FOR ALL
                    USING      (app_es_bypass() OR tenant_id = app_tenant_actual())
                    WITH CHECK (app_es_bypass() OR tenant_id = app_tenant_actual());
                """);

            // Permisos del usuario de la aplicación (también para las tablas que creen migraciones futuras).
            migrationBuilder.Sql("""
                GRANT USAGE ON SCHEMA public TO inventario_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO inventario_app;
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO inventario_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO inventario_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO inventario_app;

                -- Catálogos de la plataforma e historial de migraciones: la API solo los lee.
                REVOKE INSERT, UPDATE, DELETE ON planes, plantillas_industria, permisos, __ef_migraciones_plataforma
                    FROM inventario_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP POLICY IF EXISTS p_tenant ON sucursales;
                DROP POLICY IF EXISTS p_tenant ON usuarios;
                DROP POLICY IF EXISTS p_tenant ON tenants;
                DROP POLICY IF EXISTS p_roles_lectura ON roles;
                DROP POLICY IF EXISTS p_roles_escritura ON roles;
                ALTER TABLE sucursales DISABLE ROW LEVEL SECURITY;
                ALTER TABLE usuarios DISABLE ROW LEVEL SECURITY;
                ALTER TABLE tenants DISABLE ROW LEVEL SECURITY;
                ALTER TABLE roles DISABLE ROW LEVEL SECURITY;
                DROP FUNCTION IF EXISTS app_tenant_actual();
                DROP FUNCTION IF EXISTS app_es_bypass();
                ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE SELECT, INSERT, UPDATE, DELETE ON TABLES FROM inventario_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE USAGE, SELECT ON SEQUENCES FROM inventario_app;
                REVOKE ALL ON ALL TABLES IN SCHEMA public FROM inventario_app;
                REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM inventario_app;
                """);
        }
    }
}
