# Configuración

En **Administración › Configuración**, los **administradores del estudio** definen opciones que valen para todo el estudio. Cada vez que guardas, LegalDesk crea una **nueva versión de la configuración**, con quién la cambió y cuándo; se puede restaurar una versión anterior. Si otra persona guardó después de que abriste la pantalla, LegalDesk te avisa y te pide recargar, para que ningún cambio se pierda sin verlo.

## Registro de horas

| Campo                                                           | Qué hace                                                                                                                                                                                                                                                                                                                                |
| --------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Unidad de tiempo (minutos)**                                  | El tiempo registrado se redondea hacia arriba en múltiplos de este valor: 10 (predeterminado), 6, 5, 1 u otro de 1 a 60. Con 6, `0:07` pasa a `0:12`. Vale para registros nuevos y tiempos modificados; los ya guardados no cambian.                                                                                                    |
| **Cliente de tiempo complementario**                            | El cliente interno del estudio. Solo sus asuntos aceptan registros en **fechas futuras**, por ejemplo vacaciones programadas. Vacío, ningún asunto acepta fechas futuras.                                                                                                                                                               |
| **Asunto de vacaciones**                                        | El asunto del cliente de tiempo complementario donde se registran las vacaciones. Elige antes el cliente.                                                                                                                                                                                                                               |
| **Tipo de actividad de vacaciones**                             | El tipo de actividad de los registros que crean las vacaciones programadas.                                                                                                                                                                                                                                                             |
| **Exigir una justificación para recortar el tiempo facturable** | Activado, quien revisa las horas por asunto debe explicar por qué deja el tiempo facturable por debajo del tiempo trabajado; la justificación queda en el historial del registro. Desactivado (predeterminado), no se pide.                                                                                                             |
| **Mostrar el tiempo productivo**                                | Activado, el registro de horas y la revisión por asunto muestran el **tiempo productivo**: el que cuentan los informes de productividad. Sigue el tiempo trabajado hasta que un revisor lo cambia, nunca pasa del tiempo trabajado y no cambia el importe facturado. Desactivado (predeterminado), no aparece, pero se sigue guardando. |

Para buscar el cliente, escribe parte del nombre, del código o del CNPJ/CPF y elígelo en la lista; **Quitar** deja el campo vacío. Haz clic en **Guardar**: la pantalla confirma con el número de la nueva versión.

En la migración desde LegalDesk 12, estos campos vienen de las preferencias equivalentes de allá. **Hasta el paso a producción, cada precarga vuelve a traer los valores del sistema anterior**: lo que se cambie aquí antes vuelve al valor de allá.

Cambiar la unidad de tiempo no altera los registros ya guardados: el tiempo de un registro solo cambia cuando alguien escribe otro tiempo. Publicar otros cambios de la configuración o revertir una versión tampoco cambia esta configuración, salvo que se pida explícitamente; cada cambio queda registrado con el valor anterior y el nuevo. Si un cliente o asunto elegido aquí deja de ser válido, la pantalla muestra un aviso y la configuración no tiene efecto hasta que se revise.

## Cierre de horas

Define cuándo los días pasados **cierran para registrar horas** (ve la guía de la Hoja de tiempo). Activa uno o más tipos; un día queda cerrado cuando cualquiera de ellos lo cerró:

| Campo                                         | Qué hace                                                                                                                                                                                                                                                                                                 |
| --------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Cierre mensual**                            | Cada mes cierra después de su último día, más la tolerancia.                                                                                                                                                                                                                                             |
| **Cierre quincenal**                          | Los días 1 al 15 y 16 a fin de mes cierran por separado.                                                                                                                                                                                                                                                 |
| **Cierre el día**                             | Los períodos terminan este día de cada mes (el último día, si el mes es más corto). **Desactivado** no usa este cierre.                                                                                                                                                                                  |
| **Cierre semanal**                            | La semana empieza el día elegido y termina la víspera del siguiente: con lunes, de lunes a domingo. Cierra **el día elegido**, más la tolerancia: con 0 días, ese mismo día (aunque sea fin de semana o feriado), a la hora indicada o a las 00:00; con 1, el día hábil siguiente, como en LegalDesk 12. |
| **Cierre móvil (días hábiles)**               | Un día cierra cuando queda esta cantidad de días hábiles en el pasado (1 a 60). Vacío: desactivado.                                                                                                                                                                                                      |
| **Tolerancia (días hábiles)** y **Hasta las** | Para cada cierre activo, salvo el móvil: cuántos días hábiles el período sigue abierto después de su último día (0 a 30) y hasta qué hora del último de ellos. Sin hora, hasta el final del día. Con 0 días, el período cierra al final de su último día y la hora no cuenta.                            |

Los días hábiles son de lunes a viernes, menos los **feriados del estudio** (Administración › Feriados del estudio) que valen para la oficina de cada profesional ese mes; por eso el mismo período puede cerrar en días distintos en oficinas distintas. Haz clic en **Guardar cierre**: la pantalla lo confirma con el número de la nueva versión. El cierre vale desde ese momento para todos los usuarios, salvo los perfiles con la excepción **Puede registrar en un período cerrado**.

**Días para corregir rechazados (días hábiles)**, de 0 a 30 (2 por defecto): cuando un revisor rechaza un registro, el profesional puede corregirlo o eliminarlo hasta el fin de ese día hábil después del rechazo, aunque el día del registro ya esté cerrado por el cierre; con 0, hasta el fin del día del rechazo. Mira **Aprobación de horas** en la guía de la hoja de tiempo.

En la migración desde LegalDesk 12, el cierre y sus tolerancias se traen tal como están de las preferencias generales de cierre de horas de allá. El cierre quincenal es nuevo.

## Recordatorios de horas faltantes

**Enviar recordatorios de horas faltantes y resúmenes a los responsables** (activado por defecto) hace que LegalDesk avise a cada profesional, en días hábiles, cuando faltan horas en los días que aún puede registrar, y avise a los responsables de los grupos de trabajo sobre sus integrantes. **Tolerancia (minutos)**, de 0 a 120, ignora un día al que le falte hasta eso. Cada usuario elige la hora y la frecuencia del resumen en Preferencias › Notificaciones.

## Numeración

Define cómo los **asuntos** y los **clientes** reciben su código.

| Campo                             | Qué hace                                                                                                                                                                                                                                                                                                       |
| --------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Numeración de asuntos**         | **Por cliente** (por defecto): cada cliente empieza en el asunto 1. **Única para todo el estudio**: una sola secuencia para todos los asuntos, sea cual sea el cliente. Vale para los asuntos nuevos; los números existentes no cambian.                                                                       |
| **Formato del código del asunto** | Cómo aparece el asunto en todas las pantallas, exportaciones y facturas: `{client}` es el código del cliente, `{number}` el número del asunto y `{number:3}` el número con 3 dígitos (`007`). También valen los separadores `/ - . _` y letras (un prefijo). La pantalla muestra un ejemplo mientras escribes. |
| **Permitir escribir el código**   | Al registrar un cliente o asunto aparece el campo del código; en blanco, recibe el siguiente de la secuencia. Un código escrito debe estar libre.                                                                                                                                                              |

Ejemplos: `{client}/{number}` (por defecto) escribe **1023/7**; `{client}-{number:3}` escribe **1023-007**; con la numeración única, `{number:6}` escribe **104234**. Con la numeración por cliente, el formato debe tener `{client}`, y entre `{client}` y `{number}` debe haber un separador, para que dos asuntos nunca tengan el mismo código.

**La secuencia solo sube.** El siguiente número es el mayor de la secuencia más uno; un número que quedó libre (por ejemplo, debajo de un número escrito más alto) no se vuelve a usar. Un número escrito por encima de la secuencia la hace seguir desde él: con el cliente 1023 en el asunto 7, escribir 15 crea el **1023/15**, y el siguiente será el **1023/16**.

Al cambiar el formato, los códigos de todos los asuntos se **actualizan en segundo plano**; la pantalla muestra "Actualizando códigos: n de N" hasta terminar. Mientras tanto, y después, el asunto se sigue encontrando por el código del cliente y el número, con cualquier separador (`1023/7`, `1023-7`).

En la migración, la numeración viene de la preferencia de numeración de asuntos del sistema anterior (LegalDesk 12 o SISJURI), los códigos migrados se mantienen como están, se permite escribir el código y cada secuencia sigue después del mayor número migrado.

## Horas decimales

Donde LegalDesk muestra horas decimales (por ejemplo, en el total de la semana de la Hoja de tiempo), siempre se calculan a partir del **total en minutos**, con **dos decimales**, redondeando la mitad hacia arriba: 10 minutos = 0,17 h; 1:30 = 1,50 h. Por eso, la suma de valores ya redondeados puede diferir del total en centésimos.

## Exportaciones

**Días que los archivos exportados quedan disponibles** (de 1 a 30; predeterminado 7): cuánto tiempo después de estar listo se puede descargar el archivo de una exportación en [Mis exportaciones](/exports). Después el archivo se elimina y la exportación queda como Vencida; el registro de quién exportó qué se mantiene 5 años. Un plazo menor reduce el tiempo en que se guardan copias de datos personales.

## Tipos de cambio

**Cuando un día tiene dos tipos de cambio** (por defecto: vale el ingresado por el estudio): si un día tiene la PTAX y un tipo de cambio ingresado por el estudio para el mismo par de monedas, vale el elegido aquí. **Días hábiles hacia atrás sin tipo de cambio** (0 a 10; por defecto 5): si el día anterior a la fecha de una conversión no tiene tipo de cambio (fin de semana o feriado), vale el más reciente de estos días hábiles anteriores; con 0, solo vale el día exacto, como en SISJURI. **Importar la PTAX del Banco Central** (activado por defecto): desactivado, el estudio ingresa todos los tipos de cambio en [Tipos de cambio e índices](/indicators).

## Feriados

**Agregar solos los feriados nacionales del próximo año** (apagado por defecto): cada año, desde el 1 de noviembre, si los feriados nacionales del año siguiente todavía no están registrados, LegalDesk los agrega según la ley (Ley 662/1949, Ley 6.802/1980 y Ley 14.759/2023) y avisa a los administradores. Apagado, solo avisa, con el enlace para importarlos en Feriados del estudio. Carnaval, Miércoles de Ceniza, Viernes Santo y Corpus Christi nunca se agregan solos, porque dependen de ley estatal o municipal.

## Valor de las horas

El valor de un registro es la **tarifa horaria por el tiempo facturable**. En **Redondeo del valor de cada registro**, elige redondear **al centavo en cada registro** (lo predeterminado; por ejemplo, 70 minutos a R$ 415,00 valen R$ 484,17) o **no redondear** y dejar el redondeo para el total de la prefactura (los mismos 70 minutos valen R$ 484,1666…). Los estudios que vienen de SISJURI empiezan sin redondear, como él guardaba el valor. El redondeo es siempre comercial: medio centavo redondea hacia arriba.

**Retener prefacturas hasta la revisión por asunto** (desactivado por defecto): activado, un acuerdo de facturación solo genera prefactura cuando todos los registros facturables del período estén revisados por asunto. Hasta entonces tiene la pendiente de facturación **Horas esperando revisión por asunto**, que dice cuántos registros de cada asunto faltan. Desactivado, la prefactura sale en el acto, y cada línea muestra si el registro ya fue revisado.

## Honorario fijo

- **Anticipación de las cuotas** (en reales y en moneda extranjera): una cuota de honorario fijo entra en la prefactura cuando vence hasta tantos días después del fin del período facturado. Un cliente puede tener anticipación propia, en la ficha del cliente.
- **Los registros del período de la cuota van con ella**: en un acuerdo de honorario fijo, las horas facturables del período de referencia de una cuota facturada aparecen con ella a 0,00 y quedan facturadas; desmarcado, quedan pendientes de facturación.

En un estudio que usaba SISJURI, ambos vinieron de las preferencias de SISJURI (días de anticipación al vencimiento, nacional e internacional, y vínculo de las horas a la factura del fijo).

## Topes

**Emitir prefacturas con el tope agotado** (desactivado por defecto): en un acuerdo por hora con tope general ya facturado por completo (o reservado en prefacturas abiertas), activado, la prefactura sale en cero, con la línea **Excedente del tope del contrato** quitando los honorarios, y las horas quedan facturadas; desactivado, el acuerdo queda con la pendiente **Tope del contrato agotado** y las horas siguen por facturar. En un estudio que usaba SISJURI, viene de la preferencia de emitir prefacturas con el tope total excedido.

## Revisión de prefacturas

El **revisor predeterminado de prefacturas** revisa el asunto de una prefactura cuando nadie más puede revisarlo. Al generar, cada asunto va al primero que puede revisar prefacturas, en este orden: el revisor del asunto, el socio responsable y los otros revisores del asunto; el asunto padre (para un asunto hijo); los revisores de la prefactura del acuerdo de facturación; el socio responsable del cliente; y, por último, este revisor predeterminado. Solo se pueden elegir profesionales activos con usuario cuyo perfil tiene **Revisar mis asuntos en prefacturas** o **Revisar cualquier prefactura**.

**Es obligatorio antes de la primera prefactura.** Mientras no esté definido, la generación de prefacturas se rechaza, con un mensaje que trae aquí. Así ningún asunto queda sin alguien que pueda revisarlo. Se puede cambiar, pero no quitar. Si el revisor predeterminado pierde el permiso o deja el estudio, sigue guardado y la pantalla muestra un aviso, pero cuenta como no definido: la generación de prefacturas se rechaza hasta que elijas a otro.

## Facturas

**Vencimiento estándar** (en reales y en moneda extranjera, 30 días por defecto): para un pagador sin condiciones de pago propias, del acuerdo o del cliente, la factura vence esa cantidad de días corridos después de la emisión, el siguiente día hábil. Un cliente puede tener sus propios días, en reales y en moneda extranjera, en la tarjeta **Condiciones de pago**; la moneda de la factura elige cuál vale. En un estudio que usaba SISJURI, ambos vienen de las preferencias de vencimiento sugerido, del estudio y de cada cliente.

**Pasar el vencimiento que cae en fin de semana o feriado al siguiente día hábil** (marcado por defecto): cuando las condiciones de pago hallan un día del mes o de la semana que es sábado, domingo o feriado de la oficina de facturación, la factura vence el siguiente día hábil. Desmárcalo para mantener la fecha hallada, como hacía SISJURI.

**Avisar al emitir cuando el tipo de cambio tenga más de (días)** (7 por defecto): la ventana que emite los borradores avisa cuando un tipo de cambio congelado en la prefactura es más antiguo. Nunca bloquea la emisión; 0 apaga el aviso.
