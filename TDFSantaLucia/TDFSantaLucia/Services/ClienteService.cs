using Microsoft.AspNetCore.Identity;
using TDFSantaLucia.Constants;
using TDFSantaLucia.Models;
using TDFSantaLucia.Repositories;

namespace TDFSantaLucia.Services
{
    public class ClienteService : IClienteService
    {
        private readonly IClienteRepository _clienteRepo;
        private readonly UserManager<Usuario> _userManager;

        private const string ErrorCorreoExistente =
            "Ya existe un usuario registrado con ese correo.";
        private const string ErrorCorreoActivo =
            "Ya existe un usuario activo (empleado o cliente) registrado con ese correo.";
        private const string ErrorTelefonoExistente =
            "Ya existe un usuario registrado con ese teléfono.";

        public ClienteService(IClienteRepository clienteRepo, UserManager<Usuario> userManager)
        {
            _clienteRepo = clienteRepo;
            _userManager = userManager;
        }

        private static string GenerarUsername(string nombre, string primerApellido)
        {
            var texto = $"{nombre.Trim()}.{primerApellido.Trim()}"
                .Normalize(System.Text.NormalizationForm.FormD);

            var sb = new System.Text.StringBuilder();
            foreach (var c in texto)
            {
                var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat != System.Globalization.UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }

            return sb.ToString()
                .Normalize(System.Text.NormalizationForm.FormC)
                .Replace(" ", "")
                .ToLower();
        }

        private bool CedulaEnUso(string cedula, string? excluirUsuarioId = null)
        {
            return _userManager.Users.Any(u =>
                u.Cedula == cedula.Trim() &&
                (excluirUsuarioId == null || u.Id != excluirUsuarioId));
        }

        // Revisa si ya existe OTRO usuario (empleado o cliente, activo o inactivo) con ese correo
        private bool CorreoEnUso(string email, string? excluirUsuarioId = null)
        {
            var emailNormalizado = email.Trim().ToUpper();

            return _userManager.Users.Any(u =>
                u.NormalizedEmail == emailNormalizado &&
                (excluirUsuarioId == null || u.Id != excluirUsuarioId));
        }

        // Revisa si hay OTRO usuario ACTIVO con ese correo (se usa al activar)
        private bool CorreoActivoEnUso(string email, string? excluirUsuarioId = null)
        {
            var emailNormalizado = email.Trim().ToUpper();

            return _userManager.Users.Any(u =>
                u.NormalizedEmail == emailNormalizado &&
                u.Estado &&
                (excluirUsuarioId == null || u.Id != excluirUsuarioId));
        }

        // Revisa si ya existe OTRO usuario (empleado o cliente) con ese teléfono
        private bool TelefonoEnUso(string telefono, string? excluirUsuarioId = null)
        {
            var tel = telefono.Trim();

            return _userManager.Users.Any(u =>
                u.Telefono == tel &&
                (excluirUsuarioId == null || u.Id != excluirUsuarioId));
        }

        // Revisa si el cliente se puede desactivar (sin pedidos pendientes ni citas activas)
        private static string? ValidarDesactivacion(Cliente cliente)
        {
            var pedidosPendientes = cliente.Pedidos?.Count(p => p.Estado == "Pendiente") ?? 0;
            if (pedidosPendientes > 0)
                return $"No se puede desactivar el cliente porque tiene {pedidosPendientes} pedido(s) pendiente(s).";

            var citasActivas = cliente.Citas?.Count(c =>
                (c.Estado == "Aceptada" || c.Estado == "En Proceso") &&
                c.Fecha >= DateTime.Now) ?? 0;
            if (citasActivas > 0)
                return $"No se puede desactivar el cliente porque tiene {citasActivas} cita(s) confirmada(s) o en proceso.";

            return null;
        }

        public List<Cliente> ObtenerTodos()
            => _clienteRepo.ObtenerTodos();

        public Cliente? ObtenerPorId(int id)
            => _clienteRepo.ObtenerPorId(id);

        public async Task<(bool exito, string? error)> CrearCliente(ClienteViewModel model)
        {
            // Validar cédula duplicada
            if (!string.IsNullOrWhiteSpace(model.Cedula) && CedulaEnUso(model.Cedula))
                return (false, "Ya existe un usuario registrado con esa cédula.");

            // Correo: no puede existir en ningún usuario (activo o inactivo)
            if (CorreoEnUso(model.Email))
                return (false, ErrorCorreoExistente);

            // Teléfono: no puede existir en ningún usuario
            if (!string.IsNullOrWhiteSpace(model.Telefono) && TelefonoEnUso(model.Telefono))
                return (false, ErrorTelefonoExistente);

            var usernameBase = GenerarUsername(model.Nombre, model.Primer_Apellido);
            var username = usernameBase;
            int contador = 1;

            while (await _userManager.FindByNameAsync(username) != null)
            {
                username = $"{usernameBase}{contador}";
                contador++;
            }

            var usuario = new Usuario
            {
                UserName = username,
                Email = model.Email.Trim(),
                Nombre = model.Nombre.Trim(),
                Primer_Apellido = model.Primer_Apellido.Trim(),
                Segundo_Apellido = model.Segundo_Apellido.Trim(),
                Cedula = model.Cedula?.Trim(),
                Telefono = model.Telefono?.Trim(),
                Direccion_Exacta = model.Direccion_Exacta?.Trim(),
                Estado = model.Estado,
                EmailConfirmed = true
            };

            var resultado = await _userManager.CreateAsync(
                usuario,
                model.Password ?? "Cliente123!"
            );

            if (!resultado.Succeeded)
                return (false, string.Join(", ", resultado.Errors.Select(e => e.Description)));

            await _userManager.AddToRoleAsync(usuario, Roles.Cliente);

            var cliente = new Cliente
            {
                Usuario_ID = usuario.Id,
                Fecha_Nacimiento = model.Fecha_Nacimiento,
                Puntos_Acumulados = model.Puntos_Acumulados
            };

            _clienteRepo.Agregar(cliente);
            return (true, null);
        }

        public async Task<(bool exito, string? error)> ActualizarCliente(ClienteViewModel model)
        {
            var cliente = _clienteRepo.ObtenerPorId(model.Cliente_Id);
            if (cliente == null)
                return (false, "Cliente no encontrado.");

            var usuario = await _userManager.FindByIdAsync(cliente.Usuario_ID);
            if (usuario == null)
                return (false, "Usuario no encontrado.");

            // Si se está desactivando, validar pedidos pendientes y citas activas
            if (usuario.Estado && !model.Estado)
            {
                var errorDesactivar = ValidarDesactivacion(cliente);
                if (errorDesactivar != null)
                    return (false, errorDesactivar);
            }

            // Validar cédula duplicada excluyendo el usuario actual
            if (!string.IsNullOrWhiteSpace(model.Cedula) &&
                CedulaEnUso(model.Cedula, usuario.Id))
                return (false, "Ya existe un usuario registrado con esa cédula.");

            // Correo: no puede pertenecer a otro usuario
            if (CorreoEnUso(model.Email, usuario.Id))
                return (false, ErrorCorreoExistente);

            // Teléfono: no puede pertenecer a otro usuario
            if (!string.IsNullOrWhiteSpace(model.Telefono) &&
                TelefonoEnUso(model.Telefono, usuario.Id))
                return (false, ErrorTelefonoExistente);

            usuario.Nombre = model.Nombre.Trim();
            usuario.Primer_Apellido = model.Primer_Apellido.Trim();
            usuario.Segundo_Apellido = model.Segundo_Apellido.Trim();
            usuario.Cedula = model.Cedula?.Trim();
            usuario.Telefono = model.Telefono?.Trim();
            usuario.Direccion_Exacta = model.Direccion_Exacta?.Trim();
            usuario.Estado = model.Estado;
            usuario.Email = model.Email.Trim();

            var resultado = await _userManager.UpdateAsync(usuario);
            if (!resultado.Succeeded)
                return (false, string.Join(", ", resultado.Errors.Select(e => e.Description)));

            if (!string.IsNullOrWhiteSpace(model.Password))
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(usuario);
                var passResult = await _userManager.ResetPasswordAsync(usuario, token, model.Password);

                if (!passResult.Succeeded)
                    return (false, string.Join(", ", passResult.Errors.Select(e => e.Description)));
            }

            cliente.Fecha_Nacimiento = model.Fecha_Nacimiento;
            cliente.Puntos_Acumulados = model.Puntos_Acumulados;

            _clienteRepo.Actualizar(cliente);
            return (true, null);
        }

        public async Task<(bool exito, string? error)> CambiarEstadoAsync(int id, bool nuevoEstado)
        {
            var cliente = _clienteRepo.ObtenerPorId(id);
            if (cliente == null)
                return (false, "Cliente no encontrado.");

            var usuario = await _userManager.FindByIdAsync(cliente.Usuario_ID);
            if (usuario == null)
                return (false, "Usuario no encontrado.");

            if (usuario.Estado == nuevoEstado)
                return (false, nuevoEstado
                    ? "El cliente ya se encuentra activo."
                    : "El cliente ya se encuentra inactivo.");

            if (!nuevoEstado)
            {
                var errorDesactivar = ValidarDesactivacion(cliente);
                if (errorDesactivar != null)
                    return (false, errorDesactivar);
            }
            else
            {
               
                if (!string.IsNullOrWhiteSpace(usuario.Email) &&
                    CorreoActivoEnUso(usuario.Email, usuario.Id))
                    return (false, ErrorCorreoActivo);
            }

            usuario.Estado = nuevoEstado;
            var resultado = await _userManager.UpdateAsync(usuario);
            if (!resultado.Succeeded)
                return (false, string.Join(", ", resultado.Errors.Select(e => e.Description)));

            return (true, null);
        }
    }
}