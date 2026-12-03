# Exportaciones

**Exportar**, en toda lista que tiene ese botón (por ejemplo Clientes, Asuntos, Hoja de tiempo, Profesionales, Acuerdos de facturación, Prefacturas o Pendientes de registro), genera un archivo CSV con las filas que muestra la lista, con los mismos filtros y el mismo orden. El archivo se abre directamente en Excel.

## Listas pequeñas y grandes

- **Hasta 10.000 filas**, el archivo se descarga al instante, como cualquier descarga del navegador.
- **Más de 10.000 filas**, LegalDesk te dice cuántas filas tiene la lista y pregunta si quieres exportar en segundo plano. Si confirmas, el archivo se prepara mientras sigues trabajando, incluso en otras pantallas o con el navegador cerrado. Un aviso en la esquina de la pantalla muestra el progreso y, cuando termina, la campana te avisa que el archivo está listo.
- **Más de 1.000.000 de filas**, la exportación se rechaza: es lo máximo que pueden abrir Excel y LibreOffice. Usa los filtros para reducir la lista.

El archivo trae las filas como estaban cuando empezó la exportación: lo que alguien cambie mientras se genera nunca entra a medias. El nombre del archivo indica la fecha y la hora de ese momento, por ejemplo `casos-2026-11-29-1432.csv`.

Cada persona puede tener hasta 3 exportaciones en curso al mismo tiempo.

## En qué idioma viene el archivo

El archivo viene en el idioma en que usas LegalDesk: los títulos de las columnas ("Código", "Nombre", "Estado"), sí y no, y los estados ("En curso", "Pendiente", "Pendiente de revisión") salen en portugués, inglés o español, según el idioma elegido en el menú de tu cuenta. Las fechas (`2026-11-30`), los números (con punto decimal) y los códigos salen siempre igual, y las columnas vienen siempre en el mismo orden, en cualquier idioma: así, una planilla o un programa que lea el archivo funciona para todos.

## Mis exportaciones

En **Mis exportaciones** (en el menú de tu cuenta) están todas las listas que exportaste:

- **En curso**: las que están en cola o generándose, con su progreso y una estimación de cuánto falta.
- **Listas**: las que puedes descargar.
- **Todas**: incluso las que fallaron, se cancelaron o vencieron.

En **Acciones** puedes **Descargar** el archivo, **Cancelar** una exportación que todavía no terminó (el archivo no se genera), **Eliminar archivo** antes del plazo (el registro se mantiene) o **Exportar de nuevo** la misma lista con los mismos filtros, con los datos de ahora.

La columna **Filtros** muestra los filtros que tenía la lista cuando exportaste, tal como aparecían en pantalla: la pestaña, la búsqueda y cada filtro ("Estado: Activo", "Nombre contiene “silva”"), en el idioma en que exportaste. **Sin filtros** significa la lista completa. Las exportaciones antiguas muestran sus filtros por el nombre del campo en la lista.

## Cuánto tiempo está disponible el archivo

El archivo está disponible **7 días** después de estar listo; el administrador puede cambiar ese plazo de 1 a 30 días en Configuración. Después el archivo se elimina y la exportación aparece como **Vencida**. Para tener el archivo otra vez, usa **Exportar de nuevo**.

## Quién puede descargar

Solo quien pidió la exportación puede descargar el archivo, y solo mientras todavía pueda ver esa lista. Si la exportación tenía CPF completos, también debe seguir teniendo el permiso de exportar CPF completos. Si perdiste el permiso, LegalDesk te avisa: "Ya no tienes permiso para descargar este archivo."

LegalDesk aplica a la exportación exactamente las mismas reglas que a la pantalla: quien ve solo sus propias horas exporta solo sus propias horas, y el CPF sale enmascarado para quien no tiene el permiso de CPF completo. El aviso en la campana y el correo (si elegiste recibirlo) dicen solo el nombre de la lista y la cantidad de filas y llevan a Mis exportaciones; nunca traen el archivo.

## El registro de las exportaciones

Toda exportación queda registrada: quién exportó, con qué perfil, qué lista, con qué filtros, cuándo, cuántas filas y si tenía CPF completo, y cada vez que se descargó el archivo. Es el registro que la ley brasileña de protección de datos (LGPD, Ley 13.709/2018, art. 37) pide a quien trata datos personales. Los registros se guardan 5 años.

Quien tiene el permiso "Ver las exportaciones de todos los usuarios" (el Administrador lo tiene) ve ese registro en **Administración › Exportaciones**, puede filtrarlo y exportarlo, y puede cancelar una exportación en curso; quien la pidió recibe un aviso. Aun así, no puede descargar los archivos de otras personas.
