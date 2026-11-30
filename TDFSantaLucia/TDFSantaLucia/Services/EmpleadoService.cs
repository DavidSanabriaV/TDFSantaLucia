using Microsoft.AspNetCore.Identity;
using TDFSantaLucia.Constants;
using TDFSantaLucia.Models;
using TDFSantaLucia.Repositories;
using static TDFSantaLucia.Models.EmpleadoViewModel;

namespace TDFSantaLucia.Services
{
    public class EmpleadoService : IEmpleadoService
    {
        private readonly IEmpleadoRepository _repository;
        private readonly UserManager<Usuario> _userManager;

        private const decimal Seguro = 0.0917m;
        private const decimal Pension = 0.01m;
        private const decimal Impuesto = 0.10m;

        private const string ErrorCorreoExistente =
            "Ya existe un usuario registrado con ese correo.";
        private const string ErrorCorreoActivo =
            "Ya existe un usuario activo (empleado o cliente) registrado con ese correo.";
        private const string ErrorTelefonoExistente =
            "Ya existe un usuario registrado con ese teléfono.";

        public EmpleadoService(
            IEmpleadoRepository repository,
            UserManager<Usuario> userManager)
        {
            _repository = repository;
            _userManager = userManager;
        }

        public decimal CalcularSalarioNeto(decimal bruto)
        {
            var deducciones = bruto * (Seguro + Pension + Impuesto);
            return bruto - deducciones;
        }

        public List<string> ObtenerRoles()
            => new List<string> { Roles.Admin, Roles.Empleado };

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

        public async Task<List<Empleado>> ObtenerTodosAsync()
        {
            var empleados = _repository.ObtenerTodos();

            foreach (var emp in empleados)
            {
                if (emp.Usuario != null)
                {
                    var roles = await _userManager.GetRolesAsync(emp.Usuario);
                    emp.Usuario.RolNombre = roles.FirstOrDefault() ?? "";
                }
            }

            return empleados;
        }

        public async Task<Empleado?> ObtenerDetalleAsync(int id)
        {
            var empleado = _repository.ObtenerPorId(id);

            if (empleado?.Usuario != null)
            {
                var roles = await _userManager.GetRolesAsync(empleado.Usuario);
                empleado.Usuario.RolNombre = roles.FirstOrDefault() ?? "";
            }

            return empleado;
        }

        public async Task<EmpleadoViewModel?> ObtenerEmpleadoViewModelAsync(int id)
        {
            var empleado = _repository.ObtenerPorId(id);
            if (empleado == null) return null;

            var roles = empleado.Usuario != null
                ? await _userManager.GetRolesAsync(empleado.Usuario)
                : new List<string>();

            return new EmpleadoViewModel
            {
                Empleado_Id = empleado.Empleado_Id,
                UsuarioId = empleado.Usuario_ID,
                Nombre = empleado.Usuario?.Nombre,
                Primer_Apellido = empleado.Usuario?.Primer_Apellido,
                Segundo_Apellido = empleado.Usuario?.Segundo_Apellido,
                UserName = empleado.Usuario?.UserName,
                Email = empleado.Usuario?.Email,
                Cedula = empleado.Usuario?.Cedula,
                Telefono = empleado.Usuario?.Telefono,
                Direccion_Exacta = empleado.Usuario?.Direccion_Exacta,
                rol = roles.FirstOrDefault() ?? "",
                Puesto = empleado.Puesto,
                SalarioBruto = empleado.SalarioBruto,
                SalarioNeto = empleado.SalarioNeto,
                Estado = empleado.Estado,
                ContactosEmergencia = empleado.ContactosEmergencia.Select(c => new ContactoEmergenciaViewModel
                {
                    ContactoEmergencia_Id = c.ContactoEmergencia_Id,
                    Nombre = c.Nombre,
                    Telefono = c.Telefono,
                    Parentesco = c.Parentesco
                }).ToList(),
                Alergias = empleado.Alergias.Select(a => new AlergiaViewModel
                {
                    Alergia_Id = a.Alergia_Id,
                    Descripcion = a.Descripcion
                }).ToList(),
                Enfermedades = empleado.Enfermedades.Select(e => new EnfermedadViewModel
                {
                    Enfermedad_Id = e.Enfermedad_Id,
                    Descripcion = e.Descripcion
                }).ToList()
            };
        }

        public async Task<(bool success, string? error)> CrearEmpleadoAsync(EmpleadoViewModel model)
        {
            // Correo: no puede existir en ningún usuario (activo o inactivo)
            if (CorreoEnUso(model.Email))
                return (false, ErrorCorreoExistente);

            // Teléfono: no puede existir en ningún usuario
            if (!string.IsNullOrWhiteSpace(model.Telefono) && TelefonoEnUso(model.Telefono))
                return (false, ErrorTelefonoExistente);

            if (!string.IsNullOrWhiteSpace(model.Cedula))
            {
                var cedulaExiste = _repository.ObtenerTodos()
                    .Any(e => e.Cedula == model.Cedula.Trim());

                if (cedulaExiste)
                    return (false, "Ya existe un empleado registrado con esa cédula.");
            }

            if (string.IsNullOrWhiteSpace(model.password))
                return (false, "La contraseña es obligatoria.");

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
                Nombre = model.Nombre.Trim(),
                Primer_Apellido = model.Primer_Apellido.Trim(),
                Segundo_Apellido = model.Segundo_Apellido.Trim(),
                UserName = username,
                Email = model.Email.Trim(),
                Cedula = model.Cedula?.Trim(),
                Telefono = model.Telefono?.Trim(),
                Direccion_Exacta = model.Direccion_Exacta?.Trim(),
                Estado = model.Estado,
                EmailConfirmed = true
            };

            var result = await _userManager.CreateAsync(usuario, model.password);

            if (!result.Succeeded)
                return (false, string.Join(", ", result.Errors.Select(e => e.Description)));

            await _userManager.AddToRoleAsync(usuario, model.rol);

            var empleado = new Empleado
            {
                Usuario_ID = usuario.Id,
                Cedula = model.Cedula?.Trim(),
                Telefono = model.Telefono?.Trim(),
                Direccion_Exacta = model.Direccion_Exacta?.Trim(),
                Puesto = model.Puesto?.Trim(),
                SalarioBruto = model.SalarioBruto,
                SalarioNeto = CalcularSalarioNeto(model.SalarioBruto ?? 0),
                Estado = model.Estado,
                ContactosEmergencia = model.ContactosEmergencia.Select(c => new ContactoEmergencia
                {
                    Nombre = c.Nombre.Trim(),
                    Telefono = c.Telefono.Trim(),
                    Parentesco = c.Parentesco?.Trim()
                }).ToList(),
                Alergias = model.Alergias.Select(a => new Alergia
                {
                    Descripcion = a.Descripcion.Trim()
                }).ToList(),
                Enfermedades = model.Enfermedades.Select(e => new Enfermedad
                {
                    Descripcion = e.Descripcion.Trim()
                }).ToList()
            };

            _repository.Agregar(empleado);

            return (true, null);
        }

        public async Task<(bool success, string? error)> ActualizarEmpleadoAsync(EmpleadoViewModel model)
        {
            var existente = await _userManager.FindByIdAsync(model.UsuarioId);
            if (existente == null)
                return (false, "Usuario no encontrado.");

            if (existente.UserName != model.UserName)
            {
                var existe = await _userManager.FindByNameAsync(model.UserName);
                if (existe != null)
                    return (false, "Ya existe un usuario con ese username.");
            }

            // Correo: no puede pertenecer a otro usuario
            if (CorreoEnUso(model.Email, existente.Id))
                return (false, ErrorCorreoExistente);

            // Teléfono: no puede pertenecer a otro usuario
            if (!string.IsNullOrWhiteSpace(model.Telefono) &&
                TelefonoEnUso(model.Telefono, existente.Id))
                return (false, ErrorTelefonoExistente);

            if (!string.IsNullOrWhiteSpace(model.Cedula))
            {
                var cedulaExiste = _repository.ObtenerTodos()
                    .Any(e => e.Cedula == model.Cedula.Trim() && e.Empleado_Id != model.Empleado_Id);

                if (cedulaExiste)
                    return (false, "Ya existe un empleado registrado con esa cédula.");
            }

            existente.Nombre = model.Nombre.Trim();
            existente.Primer_Apellido = model.Primer_Apellido.Trim();
            existente.Segundo_Apellido = model.Segundo_Apellido.Trim();
            existente.UserName = model.UserName;
            existente.Email = model.Email.Trim();
            existente.Cedula = model.Cedula?.Trim();
            existente.Telefono = model.Telefono?.Trim();
            existente.Direccion_Exacta = model.Direccion_Exacta?.Trim();
            existente.Estado = model.Estado;

            var result = await _userManager.UpdateAsync(existente);
            if (!result.Succeeded)
                return (false, string.Join(", ", result.Errors.Select(e => e.Description)));

            var rolesActuales = await _userManager.GetRolesAsync(existente);
            await _userManager.RemoveFromRolesAsync(existente, rolesActuales);
            await _userManager.AddToRoleAsync(existente, model.rol);

            if (!string.IsNullOrWhiteSpace(model.password))
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(existente);
                var passResult = await _userManager.ResetPasswordAsync(existente, token, model.password);

                if (!passResult.Succeeded)
                    return (false, string.Join(", ", passResult.Errors.Select(e => e.Description)));
            }

            var empleado = new Empleado
            {
                Empleado_Id = model.Empleado_Id,
                Usuario_ID = model.UsuarioId,
                Cedula = model.Cedula?.Trim(),
                Telefono = model.Telefono?.Trim(),
                Direccion_Exacta = model.Direccion_Exacta?.Trim(),
                Puesto = model.Puesto?.Trim(),
                SalarioBruto = model.SalarioBruto,
                SalarioNeto = CalcularSalarioNeto(model.SalarioBruto ?? 0),
                Estado = model.Estado,
                ContactosEmergencia = model.ContactosEmergencia.Select(c => new ContactoEmergencia
                {
                    Nombre = c.Nombre.Trim(),
                    Telefono = c.Telefono.Trim(),
                    Parentesco = c.Parentesco?.Trim()
                }).ToList(),
                Alergias = model.Alergias.Select(a => new Alergia
                {
                    Descripcion = a.Descripcion.Trim()
                }).ToList(),
                Enfermedades = model.Enfermedades.Select(e => new Enfermedad
                {
                    Descripcion = e.Descripcion.Trim()
                }).ToList()
            };

            _repository.Actualizar(empleado);

            return (true, null);
        }

        public async Task<bool> DesactivarEmpleadoAsync(int id)
        {
            var empleado = _repository.ObtenerPorId(id);
            if (empleado == null) return false;

            if (empleado.Horarios?.Any() == true)
                throw new InvalidOperationException("No se puede desactivar un empleado con horarios asignados.");

            var tieneCitaPendiente = empleado.Citas?
                .Any(c => c.Fecha >= DateTime.Now && c.Estado != "Cancelada") == true;

            if (tieneCitaPendiente)
                throw new InvalidOperationException("No se puede desactivar el empleado hasta que la cita agendada haya pasado.");

            _repository.Desactivar(id);

            if (!string.IsNullOrWhiteSpace(empleado.Usuario_ID))
            {
                var usuario = await _userManager.FindByIdAsync(empleado.Usuario_ID);
                if (usuario != null)
                {
                    usuario.Estado = false;
                    await _userManager.UpdateAsync(usuario);

                    await _userManager.SetLockoutEnabledAsync(usuario, true);
                    await _userManager.SetLockoutEndDateAsync(usuario, DateTimeOffset.MaxValue);
                }
            }

            return true;
        }

        public async Task<(bool success, string? error)> ActivarEmpleadoAsync(int id)
        {
            var empleado = _repository.ObtenerPorId(id);
            if (empleado == null)
                return (false, "No se encontró el empleado.");

            Usuario? usuario = null;
            if (!string.IsNullOrWhiteSpace(empleado.Usuario_ID))
                usuario = await _userManager.FindByIdAsync(empleado.Usuario_ID);

            // Validar ANTES de activar: que no haya otro usuario activo con el mismo correo
            if (usuario != null && !string.IsNullOrWhiteSpace(usuario.Email) &&
                CorreoActivoEnUso(usuario.Email, usuario.Id))
            {
                return (false, ErrorCorreoActivo);
            }

            _repository.Activar(id);

            if (usuario != null)
            {
                usuario.Estado = true;
                await _userManager.UpdateAsync(usuario);

                await _userManager.SetLockoutEndDateAsync(usuario, null);
            }

            return (true, null);
        }
    }
}