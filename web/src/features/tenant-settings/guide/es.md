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

## Horas decimales

Donde LegalDesk muestra horas decimales (por ejemplo, en el total de la semana de la Hoja de tiempo), siempre se calculan a partir del **total en minutos**, con **dos decimales**, redondeando la mitad hacia arriba: 10 minutos = 0,17 h; 1:30 = 1,50 h. Por eso, la suma de valores ya redondeados puede diferir del total en centésimos.
