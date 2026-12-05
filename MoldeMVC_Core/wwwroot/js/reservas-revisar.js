// Reservas/Revisar: evita doble envio y exige aceptar las condiciones antes de registrar la reserva.
(function () {
    var form = document.getElementById("confirmarReservaForm");
    var acepta = document.getElementById("AceptaCondiciones");
    var error = document.getElementById("condiciones-error");
    if (!form || !acepta) return;
    form.addEventListener("submit", function (event) {
        if (event.submitter && event.submitter.getAttribute("form") === "volverForm") return;
        if (!acepta.checked) {
            event.preventDefault();
            if (error) error.textContent = "Debe aceptar las condiciones de la reserva.";
            acepta.focus();
            return;
        }
        if (form.dataset.enviando === "true") { event.preventDefault(); return; }
        form.dataset.enviando = "true";
        if (event.submitter) {
            event.submitter.disabled = true;
            event.submitter.textContent = "Validando reserva...";
        }
    });
})();
