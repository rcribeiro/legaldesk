# Configuración

En **Administración › Configuración**, los **administradores del estudio** definen opciones que valen para todo el estudio. Cada vez que guardas, LegalDesk crea una **nueva versión de la configuración**, con quién la cambió y cuándo; se puede restaurar una versión anterior. Si otra persona guardó después de que abriste la pantalla, LegalDesk te avisa y te pide recargar, para que ningún cambio se pierda sin verlo.

## Registro de horas

| Campo                                | Qué hace                                                                                                                                                                                                                             |
| ------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Unidad de tiempo (minutos)**       | El tiempo registrado se redondea hacia arriba en múltiplos de este valor: 10 (predeterminado), 6, 5, 1 u otro de 1 a 60. Con 6, `0:07` pasa a `0:12`. Vale para registros nuevos y tiempos modificados; los ya guardados no cambian. |
| **Cliente de tiempo complementario** | El cliente interno del estudio. Solo sus asuntos aceptan registros en **fechas futuras**, por ejemplo vacaciones programadas. Vacío, ningún asunto acepta fechas futuras.                                                            |
| **Asunto de vacaciones**             | El asunto del cliente de tiempo complementario donde se registran las vacaciones. Elige antes el cliente.                                                                                                                            |

Para buscar el cliente, escribe parte del nombre, del código o del CNPJ/CPF y elígelo en la lista; **Quitar** deja el campo vacío. Haz clic en **Guardar**: la pantalla confirma con el número de la nueva versión.

En la migración desde LegalDesk 12, estos campos vienen de las preferencias _UT_QUANT_MINUTOS_, _CLIENTE_TEMPOCOMP_ y _CASO_FERIAS_. **Hasta el paso a producción, cada precarga vuelve a traer los valores del sistema anterior**: lo que se cambie aquí antes vuelve al valor de allá.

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

Los días hábiles son de lunes a viernes, menos los **feriados del estudio** (Administración › Feriados del estudio). Haz clic en **Guardar cierre**: la pantalla lo confirma con el número de la nueva versión. El cierre vale desde ese momento para todos los usuarios, salvo los perfiles con la excepción **Puede registrar en un período cerrado**.

En la migración desde LegalDesk 12, el cierre viene de las preferencias generales _PERIODO_CORTE_MENSAL_, _PERIODO_CORTE_DATA_, _PERIODO_CORTE_SEMANAL_, _PERIODO_CORTE_N_DIAS_ y de sus tolerancias (_días/hh:mm_). Las tolerancias se traen tal como están. El cierre quincenal es nuevo.

## Horas decimales

Donde LegalDesk muestra horas decimales (por ejemplo, en el total de la semana de la Hoja de tiempo), siempre se calculan a partir del **total en minutos**, con **dos decimales**, redondeando la mitad hacia arriba: 10 minutos = 0,17 h; 1:30 = 1,50 h. Por eso, la suma de valores ya redondeados puede diferir del total en centésimos.

## Exportaciones

**Días que los archivos exportados quedan disponibles** (de 1 a 30; predeterminado 7): cuánto tiempo después de estar listo se puede descargar el archivo de una exportación en [Mis exportaciones](/exports). Después el archivo se elimina y la exportación queda como Vencida; el registro de quién exportó qué se mantiene 5 años. Un plazo menor reduce el tiempo en que se guardan copias de datos personales.
