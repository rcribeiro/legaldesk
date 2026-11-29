# Acuerdos de facturación

Un **acuerdo de facturación** es el trato con el cliente sobre cómo se cobra parte de su trabajo: el tipo de honorario, la moneda, quién paga y en qué porcentaje, quién recibe la factura. Cada acuerdo tiene un **tipo de honorario**, que define cómo se calcula.

## Tipos de honorario

En [Administración › Tipos de honorario](/billing-arrangements/fee-types), el estudio da nombre a los tipos de honorario que usa, por ejemplo "Por hora", "Mensualidad fija" o "Iguala mensual con excedente". Cada tipo tiene:

- un **código** corto y único (por ejemplo `HORA`), que no distingue mayúsculas de minúsculas;
- un **nombre** en portugués y, si quieres, en inglés y español, para quien usa LegalDesk en esos idiomas (sin ellos, aparece el nombre en portugués);
- un **método de cobro**, elegido de la lista de abajo.

Todo estudio empieza con un tipo por método (códigos `HORA`, `HORA-LG`, `HORA-LF`, `FIXO`, `MISTO`, `MINIMO` y `NCOBRAR`). Renómbralos, desactívalos o crea otros cuando quieras. No hay eliminación: un tipo **inactivo** ya no se puede elegir en nuevos acuerdos, pero los acuerdos que ya lo usan lo mantienen.

El **método de cobro** no cambia después de guardado, porque los acuerdos con ese tipo se cobran según él. Para usar otro método, crea otro tipo.

## Métodos de cobro

La plataforma define los métodos; el estudio no crea métodos nuevos, solo les da nombre.

| Método                        | Cómo cobra                                                                                                                  |
| ----------------------------- | --------------------------------------------------------------------------------------------------------------------------- |
| Por hora                      | Las horas registradas, según el tarifario del asunto.                                                                       |
| Por hora con tope general     | Las horas, hasta un tope total para el acuerdo. Lo que pase del tope aparece en la factura como valor por encima del tope.  |
| Por hora con tope por factura | Las horas, hasta un tope en cada factura.                                                                                   |
| Honorario fijo en cuotas      | Un valor fijo, en cuotas, sin depender de las horas.                                                                        |
| Fijo más horas (mixto)        | Un valor fijo cada período y, con la frecuencia propia del excedente, las horas que pasen del valor incluido en el período. |
| Valor mínimo                  | En cada período, el mayor entre el valor de las horas y un valor mínimo.                                                    |
| Sin cargo                     | No se cobra nada.                                                                                                           |

Por ejemplo, con un **valor mínimo** de R$ 10.000,00 por mes: si las horas de enero valen R$ 8.000,00, la factura es de R$ 10.000,00 (las horas más un complemento al valor mínimo de R$ 2.000,00); si las de febrero valen R$ 13.500,00, la factura es de R$ 13.500,00.

En el **mixto**, con R$ 10.000,00 por mes y excedente trimestral, si las horas del trimestre valen R$ 12.000,00 + R$ 7.000,00 + R$ 14.000,00 = R$ 33.000,00, el excedente que se cobra al final del trimestre es R$ 33.000,00 − R$ 30.000,00 = R$ 3.000,00: un mes por debajo del fijo compensa un mes por encima.

## Quién los registra

Quien tiene el permiso **Registrar tipos de honorario** en su perfil activo: Administrador y Administrador de faturamento, al comienzo. Todos los usuarios ven la lista, para elegir el tipo en los acuerdos.

## Ordenar y filtrar

Haz clic en el título de una columna para ordenar (Shift+clic suma columnas). En **Filtro avanzado**, combina condiciones, por ejemplo _Método de cobro es Valor mínimo_ o _Activo es igual a No_. El orden y los filtros quedan en la dirección de la página.
