// Catalogos/_Form: muestra los campos de la marca solo cuando el tipo es "Marca de tarjeta".
// El valor del tipo "Marca de tarjeta" llega desde la vista en el atributo data-tipo-marca.
document.addEventListener('DOMContentLoaded', function () {
    var tipo = document.getElementById('tipoCatalogo');
    var bloque = document.querySelector('[data-solo-marca]');
    if (!tipo || !bloque) return;
    var tipoMarca = tipo.dataset.tipoMarca;
    function actualizar() { bloque.hidden = tipo.value !== tipoMarca; }
    tipo.addEventListener('change', actualizar);
    actualizar();
});
