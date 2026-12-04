# Informe de migración

Cuando el estudio migra del sistema anterior a LegalDesk, el equipo de migración ejecuta primero un **análisis de preparación** (que revisa todo sin guardar nada) y después la **precarga** (que trae el historial y puede repetirse hasta el paso a producción). Cada ejecución queda registrada y aparece en esta pantalla, en **Administración › Informe de migración**. Solo los administradores del estudio la ven.

## Qué muestra el informe

- **Estado:** si la ejecución terminó y si algún registro quedó atrás. Los registros que quedaron atrás **bloquean el paso a producción**.
- **Conciliación de registros:** para personas, clientes y asuntos, cuántos registros se leyeron del sistema anterior y cuántos se crearon, actualizaron, unificaron (registros que el estudio ya unificó con otro) o no se migraron. La suma siempre debe cuadrar; la columna **Cuadra** lo muestra. Debajo, los totales en el nuevo sistema (en curso, cerrados, confidenciales…).
- **Tablas del sistema anterior:** cada fila de las tablas que LegalDesk asume se guarda en el **archivo del sistema anterior**, con todas sus columnas. Haz clic en **Mostrar tablas** para ver, por tabla, las filas leídas y guardadas y qué columnas ya usa el nuevo sistema.
- **Registros que quedaron atrás:** el motivo y los códigos en el sistema anterior, para corregirlos allí antes de la próxima ejecución. La pantalla muestra los 20 primeros de cada motivo; **Descargar la lista completa** los trae todos en una planilla.
- **Pendientes de registro:** por tipo, cuántos surgieron en la ejecución y cuántos siguen abiertos ahora. **Ver pendientes** abre la lista ya filtrada. El estudio decide si los corrige antes o después del paso a producción.
- **Divergencias intencionales:** las diferencias aprobadas entre el sistema anterior y LegalDesk que afectaron tus datos, con la explicación y dónde se decidió.
- **Ejecuciones:** el historial de todas las ejecuciones. Haz clic en **Ver** para abrir una anterior.

## Control del valor de las horas

En la precarga, LegalDesk calcula el valor de cada registro de horas traído del sistema anterior, con los tarifarios, las tarifas de los asuntos y las excepciones que vinieron con él, y lo compara con el valor que SISJURI guardaba. La sección **Valorización** (para quien puede ver importes de facturación) muestra cuántos registros dieron el mismo valor y cada diferencia:

- **explicadas** (avisos): solo redondeo; valor cero en el sistema anterior, que dejaba la hora sin valor cuando no encontraba la tarifa; tarifa propia del profesional en otra categoría que la de su registro; registro ya facturado, que mantiene el valor del sistema anterior;
- **a revisar** (en [Pendientes de registro](/data-issues)): hora sin tarifa en el tarifario, otra moneda, registro sin valor en el sistema anterior o cualquier otro valor distinto, por ejemplo un registro que el sistema anterior no revalorizó después de un cambio en el tarifario.

Los totales por moneda de los registros aún no facturados muestran cuánto facturaría cada sistema después del cambio, y la lista a revisar se puede exportar. Resuelve los registros a revisar antes de aceptar.

## Control de las prefacturas

En la precarga, LegalDesk también rehace las cuentas de las prefacturas de SISJURI: cada una **abierta** hoy y cada una **facturada en los últimos 12 meses**. Usa los mismos registros y términos de la prefactura (el descuento estándar del asunto, los porcentajes de los pagadores y el descuento distribuido al facturar) y compara por asunto, por pagador y en total. La sección **Prefacturas** muestra (los montos, solo para quien puede ver montos de facturación):

- **mismos montos**: la cuenta coincide al centavo;
- **explicadas** (avisos): un centavo entre pagadores (SISJURI redondeaba la parte de cada pagador por separado; aquí las partes siempre suman el total y el centavo sobrante va a la parte mayor); un centavo de un descuento distribuido entre asuntos, que SISJURI no devolvía; honorarios digitados al facturar, cuando el monto calculado aquí es el que SISJURI había calculado antes; un descuento estándar que cambió después de la prefactura; y diferencias que vienen solo de registros cuyo valor ya explicó el control del valor de las horas;
- **a revisar**: un registro de la prefactura que no se trajo, una revisión hecha en LegalDesk 12 que aún no había llegado a SISJURI, un total de asunto distinto de la suma de sus registros, valores de las horas aún a revisar, o cualquier otra diferencia;
- **fuera del control**: prefacturas que esta versión aún no recalcula, solo contadas: honorario mixto, honorario fijo aún no facturado, servicios tarifados, tope en un honorario fijo, registros en otra moneda (conversión), honorario fijo de un asunto que no se trajo o prefacturas sin honorarios.

Una prefactura de honorario fijo ya facturada se controla por las cuotas que facturó; las horas vinculadas a ella se facturaron en cero, junto con la cuota.

En una prefactura abierta, SISJURI aún no había dividido los montos entre los pagadores: la columna del sistema anterior muestra la división según su regla, marcada como **prevista**. En **Configuración migrada**, la sección cuenta las prefacturas cuyo asunto tiene, en el acuerdo de facturación migrado, un descuento distinto del de SISJURI, y las que reunían asuntos que quedaron en acuerdos distintos: revisa esos acuerdos antes de facturar. Cada prefactura a revisar abre sus asuntos, pagadores y registros distintos, y la lista se puede exportar.

## Reglas, prefacturas y borradores del sistema anterior

- **Reglas de facturación:** cada regla del sistema anterior se convierte en un acuerdo de facturación, con sus pagadores y sus asuntos. Solo las reglas activas reciben asuntos. Un asunto que estaba en dos reglas activas queda, para cada tipo de registro, en la más reciente, con la pendiente **Asunto en dos reglas de facturación**; un asunto sin regla queda con un acuerdo propio, con la pendiente **Asunto sin regla de facturación**. Ninguna bloquea la migración final.
- **Las prefacturas abiertas no se traen.** Los registros de una prefactura aún abierta (pendiente, revisada, en análisis…) llegan **pendientes de facturación**, libres para facturarse en LegalDesk, con la pendiente **Estaba en una prefactura abierta del sistema anterior**. El tiempo revisado viene en cada registro; las observaciones de la prefactura antigua siguen en el archivo del sistema anterior. Un registro pendiente en una prefactura **ya facturada** llega bloqueado, para que nunca se cobre dos veces, con la pendiente **En una prefactura ya facturada del sistema anterior**. El escaneo de preparación cuenta las prefacturas abiertas por estado, para que el despacho planifique su último cierre en el sistema anterior.
- **Los borradores enviados al cliente y aún no facturados bloquean la migración final.** El cliente ya tiene su número e importe: factúralos o cancélalos en el sistema anterior antes de la última ejecución.

## Aceptar el informe

En el paso a producción, el estudio revisa y acepta el informe de la última precarga (o del delta):

1. Revisa las secciones anteriores. Usa **Imprimir** para generar un PDF, si quiere guardarlo o firmarlo a mano.
2. En **Aceptación del informe**, escribe tu nombre completo y, si quieres, tu cargo y una observación.
3. Marca **Revisé este informe y lo acepto en nombre del estudio** y haz clic en **Aceptar informe**.

La aceptación queda registrada con tu usuario, la fecha y la hora, y **no se puede cambiar**. Un análisis de preparación no se acepta, ni un informe con registros que quedaron atrás: la pantalla dice el motivo cuando el botón está deshabilitado.
