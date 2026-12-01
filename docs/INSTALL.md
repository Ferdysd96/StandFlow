# Instalar StandFlow

Requiere Windows 10 (19041) o superior, 64 bits. No hace falta instalar .NET: el programa lo incluye.

## Microsoft Store (recomendado)

1. Abre el enlace oficial: <https://apps.microsoft.com/detail/9NQ5M09NRLB1>.
2. Pulsa **Obtener** o **Instalar** y sigue las instrucciones de la Store.
3. Las actualizaciones llegan automáticamente a través de la Store. No hace falta descargar nada más.

Al instalarla desde la Store no aparece la advertencia de SmartScreen, porque la Store verifica la aplicación.

## Instalador

1. Ejecuta `StandFlow-{versión}-setup.exe`. No pide permisos de administrador: se instala solo para tu usuario en `%LocalAppData%\Programs\StandFlow`.
2. Como el instalador no está firmado, Windows SmartScreen puede mostrar "Windows protegió su PC". Pulsa **Más información** y luego **Ejecutar de todas formas**.
3. Deja marcada la opción **Iniciar StandFlow con Windows** si quieres que arranque minimizado en la bandeja al iniciar sesión.
4. Si StandFlow está abierto, el instalador te pedirá cerrarlo (bandeja del sistema, clic derecho, **Salir**) antes de continuar.

Encontrarás el acceso directo en el menú Inicio.

## Versión portable

1. Descomprime `StandFlow-{versión}-portable.zip` en cualquier carpeta (por ejemplo un pendrive).
2. Ejecuta `StandFlow.exe`. El archivo `portable.txt` junto al exe activa el modo portable: los datos y logs se guardan en la subcarpeta `data\`, sin tocar tu perfil de usuario.
3. Para mover o respaldar tus datos, copia la carpeta completa. Para cambiar a la versión instalada, borra `portable.txt` (los datos no se migran solos).

## Iniciar con Windows

Se puede activar o desactivar durante la instalación o desde **Configuración** dentro de la aplicación. Al iniciar con Windows arranca minimizado en la bandeja del sistema.

## Desinstalar

Desde **Configuración de Windows, Aplicaciones, Aplicaciones instaladas**. Antes de desinstalar, cierra StandFlow desde la bandeja (**Salir**). La desinstalación elimina archivos, acceso directo, entrada de inicio automático y registro de notificaciones, y pregunta si quieres borrar también tus datos e historial. La opción predeterminada es **No**: los datos se conservan en `%LocalAppData%\StandFlow` y se reutilizan si vuelves a instalar.

## Dónde están los datos y los logs

- Instalada: `%LocalAppData%\StandFlow\standflow.db` y logs en `%LocalAppData%\StandFlow\logs\`.
- Portable: `data\standflow.db` y logs en `data\logs\`, junto al exe.

Si algo falla, el mensaje de error indica la carpeta de logs; adjunta el archivo `standflow-AAAAMMDD.log` más reciente al reportar el problema (revisa que no contenga información que no quieras compartir).
