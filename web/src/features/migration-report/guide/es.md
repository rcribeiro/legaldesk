# Informe de migración

Cuando el estudio migra del sistema anterior a LegalDesk, el equipo de migración ejecuta primero un **análisis de preparación** (que revisa todo sin guardar nada) y después la **precarga** (que trae el historial y puede repetirse hasta el paso a producción). Cada ejecución queda registrada y aparece en esta pantalla, en **Administración › Informe de migración**. Solo los administradores del estudio la ven.

## Qué muestra el informe

- **Estado:** si la ejecución terminó y si algún registro quedó atrás. Los registros que quedaron atrás **bloquean el paso a producción**.
- **Conciliación de registros:** para personas, clientes y asuntos, cuántos registros se leyeron del sistema anterior y cuántos se crearon, actualizaron, unificaron (registros que el estudio ya unificó con otro) o no se migraron. La suma siempre debe cuadrar; la columna **Cuadra** lo muestra. Debajo, los totales en el nuevo sistema (en curso, cerrados, confidenciales…).
- **Tablas del sistema anterior:** cada fila de las tablas que LegalDesk asume se guarda en el **archivo del sistema anterior**, con todas sus columnas. Haga clic en **Mostrar tablas** para ver, por tabla, las filas leídas y guardadas y qué columnas ya usa el nuevo sistema.
- **Registros que quedaron atrás:** el motivo y los códigos en el sistema anterior, para corregirlos allí antes de la próxima ejecución. La pantalla muestra los 20 primeros de cada motivo; **Descargar la lista completa** los trae todos en una planilla.
- **Pendientes de registro:** por tipo, cuántos surgieron en la ejecución y cuántos siguen abiertos ahora. **Ver pendientes** abre la lista ya filtrada. El estudio decide si los corrige antes o después del paso a producción.
- **Divergencias intencionales:** las diferencias aprobadas entre el sistema anterior y LegalDesk que afectaron sus datos, con la explicación y dónde se decidió.
- **Ejecuciones:** el historial de todas las ejecuciones. Haga clic en **Ver** para abrir una anterior.

## Aceptar el informe

En el paso a producción, el estudio revisa y acepta el informe de la última precarga (o del delta):

1. Revise las secciones anteriores. Use **Imprimir** para generar un PDF, si quiere guardarlo o firmarlo a mano.
2. En **Aceptación del informe**, escriba su nombre completo y, si quiere, su cargo y una observación.
3. Marque **Revisé este informe y lo acepto en nombre del estudio** y haga clic en **Aceptar informe**.

La aceptación queda registrada con su usuario, la fecha y la hora, y **no se puede cambiar**. Un análisis de preparación no se acepta, ni un informe con registros que quedaron atrás: la pantalla dice el motivo cuando el botón está deshabilitado.
