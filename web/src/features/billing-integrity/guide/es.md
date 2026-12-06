# Integridad de la facturación

En **Administración › Integridad de la facturación**, el administrador sigue una verificación que la plataforma hace sola cada noche, después de las 2:00 (hora de Brasilia). Compara entre sí las cifras de la facturación: los totales de las prefacturas, la numeración de las series de facturas y borradores, los importes de las facturas y borradores emitidos y los registros de horas facturados. Si algo no coincide, la diferencia aparece en esta página.

## Nada que hacer en la facturación

Estas son verificaciones de la propia plataforma. **Ningún usuario causó estas diferencias** y **nada en esta página modifica la facturación**: no hay botones, y el trabajo del equipo de facturación sigue con normalidad. Si aparece una diferencia **abierta**, comunícate con soporte e indica el **código** de la verificación (por ejemplo `invoice-number-gap`) y el documento que muestra la fila.

## Abiertas, por confirmar y resueltas

- **Por confirmar:** la diferencia se encontró una vez. Un documento puede haberse estado guardando justo en el momento de la verificación, por eso la plataforma espera a la noche siguiente. Si no vuelve a aparecer, pasa a **Resueltas**.
- **Abiertas:** la diferencia se encontró dos noches seguidas. Es la pestaña que hay que informar a soporte.
- **Resueltas:** la verificación ya no encuentra la diferencia; la fila muestra cuándo.

Encima de las pestañas, la **última verificación** indica cuándo se ejecutó, cuántos elementos verificó y cuántas diferencias encontró y resolvió. Una prefactura cuyos registros de horas todavía se estaban actualizando se verifica la noche siguiente; si esa misma actualización aún no terminó, se convierte en una diferencia. Si la verificación encuentra demasiadas diferencias de un mismo tipo (más de mil), guarda las primeras y muestra cuántas no guardó: comuníquese con soporte. Antes de la primera noche, la página avisa que la verificación aún no se ejecutó.

## Qué revisa cada verificación

| Verificación                                   | Código                       | Qué significa                                                                                                                      |
| ---------------------------------------------- | ---------------------------- | ---------------------------------------------------------------------------------------------------------------------------------- |
| Totales de la prefactura vs. asuntos           | `prebill-totals-sections`    | Los totales de la prefactura no coinciden con la suma de sus asuntos.                                                              |
| Totales de la prefactura vs. pagadores         | `prebill-totals-payors`      | Los importes de los pagadores no suman los totales de la prefactura.                                                               |
| Números saltados en la serie                   | `invoice-number-gap`         | Faltan números en una serie de facturas o borradores, sin rango reservado ni cambio del administrador que lo explique.             |
| Último número emitido de la serie              | `invoice-highest-issued`     | Hay un documento con número mayor al último emitido de la serie, o el próximo número no es mayor que él.                           |
| Factura duplicada                              | `invoice-live-duplicate`     | Dos facturas emitidas para la misma prefactura y el mismo pagador.                                                                 |
| Importes de la emisión                         | `issuance-amounts`           | Los importes de una factura o borrador difieren de los registrados en su emisión.                                                  |
| Factura vs. borrador                           | `draft-invoice-mismatch`     | Una factura emitida a partir de borradores aprobados no coincide con su borrador.                                                  |
| Registros de horas no marcados como facturados | `entries-not-billed`         | Registros de horas de una prefactura ya facturada no están marcados como Facturados por una de sus facturas ni castigados.         |
| Registros facturados por una factura anulada   | `entries-billed-by-canceled` | Todas las facturas de la prefactura se anularon, pero hay registros de horas que siguen marcados como Facturados por una de ellas. |
| Registros de horas aún en actualización        | `entries-still-marking`      | La marcación de los registros de horas de una prefactura facturada no terminó desde la verificación anterior.                      |

## Leer una diferencia

Cada fila muestra la verificación, el documento (prefactura, factura, borrador o serie, con su número; la prefactura, la factura y la serie se abren con un clic), cuándo se vio por primera y por última vez y cuántas veces. En **Ver detalles** aparecen los importes comparados lado a lado, con la fila que difiere resaltada, o los números que faltan en la serie, o los registros de horas involucrados. Soporte pedirá estos detalles.
