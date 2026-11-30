# Facturación electrónica LEDES (códigos LEDES)

Los clientes corporativos, en general multinacionales, exigen que el estudio les facture por **facturación electrónica LEDES**: un archivo en formato **LEDES**, con cada registro de horas clasificado por **códigos de tarea y de actividad** (los códigos UTBMS, como `L110` y `A102`). En LegalDesk, la facturación electrónica LEDES se activa **por cliente**, y quien registra horas en los asuntos de ese cliente elige los códigos de una lista predefinida, el **conjunto de códigos**.

## Conjuntos de códigos

En **Administración › Códigos LEDES** están los conjuntos de códigos del estudio. Solo los perfiles con el permiso **Gestionar los códigos LEDES y la facturación electrónica LEDES de los clientes** (entre los perfiles predefinidos: Administrador y Administrador de facturación) cambian esta pantalla.

- **Conjuntos oficiales:** los códigos UTBMS publicados por el LEDES Oversight Committee (utbms.com), listos para usar: **Litigio** (5 fases y 29 tareas, ABA 1997) y **Asesoría** (4 códigos, ABA 1997), cada uno con los 11 códigos de **actividad** de la ABA (1997). Haz clic en **Activar** para copiar el conjunto a tu estudio. La copia guarda el origen, la versión y el aviso de derechos de autor de la ABA, que siempre aparece junto al conjunto.
- **Conjunto propio:** haz clic en **Nuevo conjunto**, ingresa una **sigla** (hasta 30 caracteres, sin espacios) y un nombre, y agrega los códigos. Úsalo para los códigos que definió un cliente (por ejemplo, `X900` a `X998`).
- **Códigos:** cada código tiene un **tipo** (fase, tarea, actividad o gasto), el **código** (hasta 10 caracteres, el límite de LEDES XML) y un nombre. En un conjunto con fases, cada tarea pertenece a una fase. Los cuatro códigos de Asesoría, `C100` a `C400`, se usan como tareas sin fase: el archivo LEDES los lleva en el campo de código de tarea.

Nada se elimina: un conjunto o un código se **desactiva**. Una fase solo se desactiva después de sus tareas, y una tarea solo se reactiva con su fase activa. Un código desactivado ya no se puede elegir en registros nuevos o editados, y un conjunto desactivado no se puede elegir de nuevo para un cliente. La sigla de un conjunto no cambia una vez creada.

## Activar la facturación electrónica LEDES de un cliente

En la pantalla del cliente, en la sección **Facturación electrónica LEDES**, haz clic en **Cambiar la facturación electrónica LEDES** y:

1. Marca **¿Usa facturación electrónica LEDES?**.
2. Elige el **conjunto de códigos** que usa el cliente.
3. Elige el **formato LEDES** que recibe el cliente (1998B, 1998BI V2 o V5, XML 2.0, 2.1 o 2.2).
4. En **Códigos obligatorios**, marca lo que exige el cliente: **tarea** y **actividad** (las dos, por defecto) y **gasto** (para los gastos, cuando existan).
5. Haz clic en **Guardar**.

## Registrar horas con códigos

Cuando el asunto elegido en **Registrar horas** es de un cliente con facturación electrónica LEDES, aparece una sección con tres campos: **Fase (LEDES)**, **Tarea (LEDES)** y **Actividad (LEDES)**. Escribe parte del código o del nombre y elige de la lista (las flechas y Enter también funcionan).

- Elegir la **tarea** completa su **fase**. Elegir una **fase** muestra solo las tareas de esa fase; una fase sin tarea no se acepta.
- Al cambiar el asunto, los códigos se eligen de nuevo: el otro cliente puede usar otro conjunto.
- Los códigos que exige el cliente llevan el asterisco de siempre.
- El sistema verifica al guardar: cada código debe existir y estar **activo** en el conjunto del cliente; la tarea debe ser de la fase elegida; una actividad necesita una tarea ("Activity Codes should not be used without Task Codes", regla de LEDES); y los códigos obligatorios deben estar completos.
- En asuntos de clientes sin facturación electrónica LEDES, los códigos no se guardan.

## Por qué los códigos no cambian después

Los códigos se **copian** en el registro como texto, con la sigla del conjunto. Por eso, renombrar o desactivar un código, o cambiar el conjunto del cliente, **nunca altera** las horas ya registradas.

La consecuencia: al **editar** un registro cuyo código se desactivó, o al moverlo a un asunto de un cliente con otro conjunto, hay que elegir códigos activos del conjunto actual. Los registros hechos antes de activar la facturación electrónica LEDES no tienen códigos; al editarlos, los códigos pasan a ser obligatorios.

En el **Timesheet**, la columna **LEDES** muestra la tarea y la actividad de cada registro, y el **filtro avanzado** encuentra registros por conjunto, fase, tarea o actividad (por ejemplo, "Tarea (LEDES) está vacío"). La exportación incluye las cuatro columnas.

## Unidad de tiempo recomendada

Los clientes con facturación electrónica LEDES suelen exigir horas en décimos (0,1 h). Usa una unidad de tiempo de 6 minutos para que las horas del archivo LEDES coincidan exactamente con el monto de la factura. La unidad de tiempo del estudio está en **Administración › Configuración**.
