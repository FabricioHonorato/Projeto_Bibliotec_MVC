
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.SqlServer.Query.Internal;
using Projeto_Bibliotec_MVC.Data;
using Projeto_Bibliotec_MVC.Models;
using Projeto_Bibliotec_MVC.ViewModels;

namespace Projeto_Bibliotec_MVC.Controllers;

[Authorize(Roles = "Administrador")]
public class UsuarioController : Controller
{
    private readonly AppDbContext _context;

    // Permite acessar as informações do ambiente da aplicação, como o caminho da pasta wwwroot
    private readonly IWebHostEnvironment _environment;
    private readonly IPasswordHasher<Usuario> _passwordHasher;

    public UsuarioController(
        AppDbContext context,
        IWebHostEnvironment environment,
        IPasswordHasher<Usuario> passwordHasher)
    {
        _context = context;
        _environment = environment;
        _passwordHasher = passwordHasher;
    }

    // Carrega os cursos cadastrados no banco de dados
    // ViewBag -> utiliza tipagem dinamica, permitindo criar e acessar as propriedas sem precisae realizar uma conversao explicita de tipo
    private async Task CarregarCursos()
    {
        ViewBag.Cursos = await _context.Curso
            .OrderBy(c => c.Nome)
            .ToListAsync();
    }

    [HttpGet]
    public async Task<IActionResult> Cadastrar()
    {
        // carrega os cursos cadastrados
        await CarregarCursos();

        // retorna a view com uma ViewModel vazia
        // por boas práticas, é legal retornar a view model para garantir wue o model seja inicializado
        // Instanciando o objeto CadastrarUsuarioViewModel
        return View(new CadastrarUsuarioViewModel());
    }

    [HttpPost]
    public async Task<IActionResult> Cadastrar(CadastrarUsuarioViewModel model)
    {
        if (model.TipoUsuario != "Aluno" && model.TipoUsuario != "Administrador")
        {
            ModelState.AddModelError("TipoUsuario", "Tipo de usuário inválido.");
        }

        bool emailExiste = await _context.Usuario.AnyAsync(u => u.Email == model.Email);

        if (emailExiste)
        {
            ModelState.AddModelError("Email", "Este e-mail já está cadastrado.");
        }

        // valida campos especificos de aluno
        if (model.TipoUsuario == "Aluno")
        {
            // valida se o campo está vazio ou se possui espaços em branco
            if (string.IsNullOrWhiteSpace(model.Matricula))
            {
                ModelState.AddModelError("Matricula", "Informe a matrícula.");
            }
            else
            {
                bool matriculaExiste = await _context.Aluno.AnyAsync(a => a.Matricula == model.Matricula);

                if (matriculaExiste)
                {
                    ModelState.AddModelError("Matricula", "Esta matrícula já está cadastrada.");
                }
            }

            if (!model.DataNascimento.HasValue)
            {
                ModelState.AddModelError("DataNascimento", "Informe a data de nascimento.");
            }
            else if (model.DataNascimento.Value >= DateOnly.FromDateTime(DateTime.Today))
            {
                ModelState.AddModelError("DataNascimento", "Data de nascimento inválida.");
            }

            bool cursoExiste = await _context.Curso.AnyAsync(c => c.IdCurso == model.IdCurso);

            if (!cursoExiste)
            {
                ModelState.AddModelError("IdCurso", "Selecione um curso válido.");
            }
        }

        // Valida os campos especificos do administrador 
        if (model.TipoUsuario == "Administrador")
        {
            if (string.IsNullOrEmpty(model.NIF))
            {
                ModelState.AddModelError("NIF", "Informe o NIF."); // NIF: Número de Identificação Fiscal(EX: cadastro unico do administrador)
            }
            else
            {
                bool nifExiste = await _context.Administrador.AnyAsync(a => a.NIF == model.NIF);

                if (nifExiste)
                {
                    ModelState.AddModelError("NIF", "Este NIF já está cadastrado.");
                }
            }
        }

        // verifica a extensao da imagem
        if (model.Foto != null)
        {
            // obtem a etensao do arquivo e converte para letras minusculas
            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();

            string[] extensoesPermitidas = { ".jpg", ".jpeg", ".png", ".webp" };

            // verifica se a extensao do arquivo esta entre as extensoes permitidas
            // Contains(extensao) -> Verifica se determinado valor está dentro do array e retorna true ou false
            if (!extensoesPermitidas.Contains(extensao))
            {
                ModelState.AddModelError("Foto", "Formato de imagem inválido.");
            }
        }

        // Verifica se existem erros de validação
        if (!ModelState.IsValid)
        {
            // temos que carregar os cursos novamente, pois o viewbag não mantém os dados entre as requisições
            // para preencher o select novamente, precisamos chamar o método CarregarCursos() novamente
            await CarregarCursos();
            return View(model);
        }

        Usuario usuario = new Usuario
        {
            Nome = model.Nome,
            Email = model.Email,
            DataCadastro = DateTime.Now,
            Excluido = false
        };

        // gera o hash da senha
        usuario.Senha = _passwordHasher.HashPassword(usuario, model.Senha);

        if (model.Foto != null)
        {
            // define a pasta onde as fotos serão armazenadas
            // _environment.WebRootPath -> retorna o caminho físico da pasta wwwroot
            // Path.Combine() -> Combina as partes do caminho, utilizando separadores do sistema operacional
            // "imgs", "usuarios": são subpastas onde as imagens serão armazenadas
            // wwwroot/imgs/usuarios
            var pasta = Path.Combine(_environment.WebRootPath, "imgs", "usuarios");

            // cria a pasta caso ela não exista
            Directory.CreateDirectory(pasta);

            // obtém a extensão da imagem (que já validamos antes)
            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();

            // "ex: 123456.png"
            var nomeArquivo = Guid.NewGuid().ToString() + extensao;

            // monta o caminho completo do arquivo
            var caminho = Path.Combine(pasta, nomeArquivo);

            // Salva a imagem
            // FileStream(): classe utilizada para realizar operações de leitura e escrita em arquivos
            // FileMode.Create: cria um novo arquivo ou sobrescreve um existente
            using (var stream = new FileStream(caminho, FileMode.Create))
            {
                // CopyToAsync(stream): copia o conteúdo da foto que o usuário enviou(model.Foto) enviando para o arquivo
                await model.Foto.CopyToAsync(stream);
            }

            // Define o caminho da foto no banco de dados
            usuario.CaminhoFoto = "/imgs/usuarios/" + nomeArquivo;

        }

        // Adiciona o usuario ao contexto(_context) para ser salvo no banco de dados
        _context.Usuario.Add(usuario);

        // Cria o registro específico do aluno
        if (model.TipoUsuario == "Aluno")
        {
            Aluno aluno = new Aluno
            {
                IdAlunoNavigation = usuario,
                Matricula = model.Matricula!,
                Celular = model.Celular,
                DataNascimento = model.DataNascimento!.Value,
                IdCurso = model.IdCurso!.Value,
                EmailVerificado = false
            };

            _context.Aluno.Add(aluno);
        }

        if (model.TipoUsuario == "Administrador")
        {
            Administrador administrador = new Administrador
            {
                IdAdministradorNavigation = usuario,
                NIF = model.NIF!,
                NivelAcesso = 1
            };

            _context.Administrador.Add(administrador);
        }

        // Salva o usuário e seu respectivo perfil (adm ou aluno)
        await _context.SaveChangesAsync();

        // armazena uma mensagem temporaria de sucesso
        // podemos estilizar depois
        TempData["Sucesso"] = "Usuário cadastrado com sucesso!";

        return RedirectToAction("Index");
    }


    [HttpGet]
    public async Task<IActionResult> Index(string? busca, int? idCurso, string? tipoUsuario, bool? excluido)
    {
        // Cria a consulta dos usuários gerais e seus relacionamentos (JOIN)
        var consulta = _context.Usuario
            // Carrega os dados do aluno e do curso associado a ele
            // Include: carrega um relacionamento direto da entidade principal (Usuario)
            .Include(u => u.Aluno)
                // ThenInclude: carrega um relacionamento direto da entidade incluida anteriormente (Aluno)
                .ThenInclude(a => a!.IdCursoNavigation)
            .Include(u => u.Administrador)
            // AsQueryble(): Permite construir a consulta antes de executá-la
            // possibilita adicionar filtros, ordenações e outras condições antes da busca do banco de dados
            .AsQueryable();

        // se existir alguma coisa na busca, vai procurar por email, nome ou curso
        if (!string.IsNullOrWhiteSpace(busca))
        {
            consulta = consulta.Where(u =>
                u.Nome.Contains(busca) ||
                u.Email.Contains(busca) ||
                (u.Aluno != null &&
                    u.Aluno.IdCursoNavigation.Nome.Contains(busca))
            );
        }

        // Filtra pelo curso selecionado
        if (idCurso.HasValue)
        {
            consulta = consulta.Where(u =>
                u.Aluno != null &&
                u.Aluno.IdCurso == idCurso.Value
            );
        }

        // Filtra pelo tipo de usuário
        if (tipoUsuario == "Aluno")
        {
            consulta = consulta.Where(u => u.Aluno != null);
        }
        else if (tipoUsuario == "Administrador")
        {
            consulta = consulta.Where(u => u.Administrador != null);
        }

        // Filtra pelo status do usuario
        if (excluido.HasValue)
        {
            consulta = consulta.Where(u => u.Excluido != null);
        }

        // Carrega os cursos disponíveis para o 
        await CarregarCursos();

        // Mantém os valores preenchidos nos campos de busca e filtros
        ViewBag.Busca = busca;
        ViewBag.IdCurso = idCurso;
        ViewBag.TipoUsuario = tipoUsuario;
        ViewBag.Excluido = excluido;

        // Executa a consulta e ordena os usuários pelo nome
        var usuarios = await consulta
            .OrderBy(u => u.Nome)
            .ToListAsync();

        // retorna a visualização da index(listagem de usuários), com os usuários encontrados (com filtro ou não)
        return View(usuarios);
    }

    [HttpPost]
    public async Task<IActionResult> Excluir(int id)
    {
        // Obtem o ID do usuário autenticado
        var idUsuarioLogado = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (idUsuarioLogado == id.ToString())
        {
            TempData["Erro"] = "Você não pode excluir sua própria conta.";
            return RedirectToAction("Index");
        }

        // Busca o usuário pelo id
        var usuario = await _context.Usuario.FirstOrDefaultAsync(u => u.IdUsuario == id);

        // Verifica se o usuario existe
        if (usuario == null)
        {
            return NotFound();
        }

        // Realiza a exclusão lógica do usuário
        usuario.Excluido = true;

        // salva a alteração no banco de dados
        await _context.SaveChangesAsync();

        // Define mensagem de sucesso
        TempData["Sucesso"] = "Usuario excluído com sucesso";

        // Redireciona para a listagem de usuários (atualizada)
        return RedirectToAction("Index");

    }

    // carrega o formulário de edição do usuário
    [HttpGet]
    public async Task<IActionResult> Editar(int id)
    {
        // Busca o usuário e seus relacionamentos
        var usuario = await _context.Usuario
            .Include(u => u.Aluno)
            .Include(u => u.Administrador)
            .FirstOrDefaultAsync(u => u.IdUsuario == id);

        if (usuario == null)
        {
            return NotFound();
        }

        // carrega os cursos disponíveis
        await CarregarCursos();

        var model = new EditarUsuarioViewModel
        {
            IdUsuario = usuario.IdUsuario,
            Nome = usuario.Nome,
            Email = usuario.Email,
            CaminhoFoto = usuario.CaminhoFoto,

            TipoUsuario = usuario.Administrador != null
                ? "Administrador"
                : "Aluno",

            Celular = usuario.Aluno?.Celular,
            DataNascimento = usuario.Aluno?.DataNascimento,
            Matricula = usuario.Aluno?.Matricula,
            IdCurso = usuario.Aluno?.IdCurso,
            NIF = usuario.Administrador?.NIF
        };

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Editar(EditarUsuarioViewModel model)
    {
        // Busca o usuário e seus relacionamentos
        var usuario = await _context.Usuario
            .Include(u => u.Aluno)
            .Include(u => u.Administrador)
            .FirstOrDefaultAsync(u => u.IdUsuario == model.IdUsuario);

        if (usuario == null)
        {
            return NotFound();
        }

        // Obtem o tipo de usuario diretamente do banco de dados
        model.TipoUsuario = usuario.Administrador != null
            ? "Administrador"
            : "Aluno";

        // Mantém o caminho da foto atual
        model.CaminhoFoto = usuario.CaminhoFoto;

        // Verifica se o email pertence a outro usuario
        bool emailExiste = await _context.Usuario
            .AnyAsync(u =>
                u.Email == model.Email &&
                u.IdUsuario != model.IdUsuario
            );

        if (emailExiste)
        {
            ModelState.AddModelError("Email", "Este e-mail já está cadastrado.");
        }

        if (usuario.Aluno != null)
        {
            if (string.IsNullOrWhiteSpace(model.Matricula))
            {
                ModelState.AddModelError("Matricula", "Informe a matrícula");
            }
            else
            {
                bool matriculaExiste = await _context.Aluno
                    .AnyAsync(a =>
                        a.Matricula == model.Matricula &&
                        a.IdAluno != model.IdUsuario
                    );

                if (matriculaExiste)
                {
                    ModelState.AddModelError("Matricula", "Esta matrícula já está cadastrada");
                }
            }

            if (!model.DataNascimento.HasValue)
            {
                ModelState.AddModelError("DataNascimento", "Data de nascimento inválida");
            }
            else if (model.DataNascimento.Value >= DateOnly.FromDateTime(DateTime.Now))
            {
                ModelState.AddModelError("DataNascimento", "Data de nascimento inválida.");
            }

            bool cursoExiste = await _context.Curso.AnyAsync(c => c.IdCurso == model.IdCurso);

            if (!cursoExiste)
            {
                ModelState.AddModelError("IdCurso", "Selecione um curso válido.");
            }
        }

        if (usuario.Administrador != null)
        {
            if (string.IsNullOrWhiteSpace(model.NIF))
            {
                ModelState.AddModelError("NIF", "Informe o NIF.");
            }
            else
            {
                bool nifExiste = await _context.Administrador
                    .AnyAsync(a =>
                        a.NIF == model.NIF &&
                        a.IdAdministrador != model.IdUsuario
                    );

                if (nifExiste)
                {
                    ModelState.AddModelError("NIF", "Este NIF já está cadastrado.");
                }
            }
        }

        if (model.Foto != null)
        {
            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();

            string[] extensoesPermitidas = { ".jpg", ".jpeg", ".png", ".webp" };

            if (!extensoesPermitidas.Contains(extensao))
            {
                ModelState.AddModelError("Foto", "Formato de imagem inválido.");
            }
        }

        if (!ModelState.IsValid)
        {
            await CarregarCursos();
            return View(model);
        }

        // Atualiza os dados do usuario
        usuario.Nome = model.Nome;
        usuario.Email = model.Email;

        if (!string.IsNullOrWhiteSpace(model.Senha))
        {
            usuario.Senha = _passwordHasher.HashPassword(usuario, model.Senha);
        }

        if (usuario.Aluno != null)
        {
            usuario.Aluno.Celular = model.Celular;
            usuario.Aluno.DataNascimento = model.DataNascimento!.Value;
            usuario.Aluno.Matricula = model.Matricula!;
            usuario.Aluno.IdCurso = model.IdCurso!.Value;
        }

        if (usuario.Administrador != null)
        {
            usuario.Administrador.NIF = model.NIF!;
        }

 if (model.Foto != null)
        {
            var pasta = Path.Combine(_environment.WebRootPath, "imgs", "usuarios");
            Directory.CreateDirectory(pasta);

            var extensao = Path.GetExtension(model.Foto.FileName).ToLower();
            var nomeArquivo = Guid.NewGuid().ToString() + extensao;
            var caminho = Path.Combine(pasta, nomeArquivo);

            using (var stream = new FileStream(caminho, FileMode.Create))
            {
                await model.Foto.CopyToAsync(stream);
            }

            usuario.CaminhoFoto = "/imgs/usuarios/" + nomeArquivo;
        }

        // salva alterações no banco de dados
        await _context.SaveChangesAsync();

        TempData["Sucesso"] = "Usuário atualizado com sucesso.";

        return RedirectToAction("Index");

    }

}