using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TDFSantaLucia.Constants;
using TDFSantaLucia.Models;
using TDFSantaLucia.Repositories;

namespace TDFSantaLucia.Services
{
    public class CuentaService : ICuentaService
    {
        private readonly UserManager<Usuario> _userManager;
        private readonly SignInManager<Usuario> _signInManager;
        private readonly IClienteRepository _clienteRepo;

        public CuentaService(
            UserManager<Usuario> userManager,
            SignInManager<Usuario> signInManager,
            IClienteRepository clienteRepo)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _clienteRepo = clienteRepo;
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

        public async Task<(bool Succeeded, string? ErrorMessage)> LoginAsync(
            string correo, string password, bool rememberMe)
        {
            if (string.IsNullOrEmpty(correo) || correo.Any(char.IsWhiteSpace))
                return (false, "Correo o contraseña incorrectos.");

            var correoNormalizado = correo.Trim().ToUpper();

            // Por si quedaron cuentas duplicadas de antes: se prioriza la activa.
            var usuarios = await _userManager.Users
                .Where(u => u.NormalizedEmail == correoNormalizado)
                .ToListAsync();

            var usuario = usuarios.FirstOrDefault(u => u.Estado) ?? usuarios.FirstOrDefault();

            if (usuario == null)
                return (false, "Correo o contraseña incorrectos.");

            if (!usuario.Estado)
                return (false, "Tu cuenta está inactiva. Contacta al administrador.");

            var result = await _signInManager.PasswordSignInAsync(
                usuario.UserName!, password, rememberMe, lockoutOnFailure: false);

            if (result.Succeeded)
                return (true, null);

            return (false, "Correo o contraseña incorrectos.");
        }

        public async Task LogoutAsync()
        {
            await _signInManager.SignOutAsync();
        }

        public async Task<(bool Succeeded, string? ErrorMessage)> RegistrarClienteAsync(RegisterViewModel model)
        {
            if (model.Email.Any(char.IsWhiteSpace))
                return (false, "El correo no puede contener espacios.");

            // Correo: no puede existir en ningún usuario (activo o inactivo)
            var emailNormalizado = model.Email.Trim().ToUpper();
            var correoEnUso = await _userManager.Users
                .AnyAsync(u => u.NormalizedEmail == emailNormalizado);

            if (correoEnUso)
                return (false, "Ya existe un usuario registrado con ese correo.");

            // Teléfono: no puede existir en ningún usuario
            if (!string.IsNullOrWhiteSpace(model.Telefono))
            {
                var telefono = model.Telefono.Trim();
                var telefonoEnUso = await _userManager.Users
                    .AnyAsync(u => u.Telefono == telefono);

                if (telefonoEnUso)
                    return (false, "Ya existe un usuario registrado con ese teléfono.");
            }

            // Cédula duplicada
            if (!string.IsNullOrWhiteSpace(model.Cedula))
            {
                var cedula = model.Cedula.Trim();
                var cedulaExistente = await _userManager.Users
                    .AnyAsync(u => u.Cedula == cedula);

                if (cedulaExistente)
                    return (false, "Ya existe una cuenta registrada con esa cédula.");
            }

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
                Estado = true,
                EmailConfirmed = true
            };

            var resultado = await _userManager.CreateAsync(usuario, model.Password);
            if (!resultado.Succeeded)
                return (false, string.Join(", ", resultado.Errors.Select(e => e.Description)));

            await _userManager.AddToRoleAsync(usuario, Roles.Cliente);

            var cliente = new Cliente
            {
                Usuario_ID = usuario.Id,
                Fecha_Nacimiento = model.Fecha_Nacimiento,
                Puntos_Acumulados = 0
            };

            _clienteRepo.Agregar(cliente);

            await _signInManager.SignInAsync(usuario, isPersistent: false);

            return (true, null);
        }
    }
}