using API.FurnitureStore.API.Configurations;
using API.FurnitureStore.Data;
using API.FurnitureStore.Shared.Auth;
using API.FurnitureStore.Shared.Common;
using API.FurnitureStore.Shared.DTOs;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Text;
using System.Text.Encodings.Web;
using System.Threading.Tasks;

namespace API.FurnitureStore.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthenticationController : ControllerBase
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly JwtConfig _jwtConfig;
        private readonly IEmailSender _emailSender;
        private readonly APIFurnitureStoreContext _context;
        private readonly TokenValidationParameters _tokenValidationParameters;
        private readonly ILogger<AuthenticationController> _logger;

        public AuthenticationController(UserManager<IdentityUser> userManager, 
            IOptions<JwtConfig> jwtConfig,
            IEmailSender emailSender,
            APIFurnitureStoreContext context,
            TokenValidationParameters tokenValidationParameters,
            ILogger<AuthenticationController> logger)
        {
            _userManager = userManager;
            _jwtConfig = jwtConfig.Value;
            _emailSender = emailSender;
            _context = context;
            _tokenValidationParameters = tokenValidationParameters;
            _logger = logger;
        }

        [HttpPost("Register")]
        public async Task<IActionResult> Register([FromBody] UserRegistrationRequestDto request)
        {
            _logger.LogWarning("A user is trying to register with email: {Email}", request.EmailAddress);

            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            //Verify if email already exists
            var emailExists = await _userManager.FindByEmailAsync(request.EmailAddress);
            if (emailExists != null)
            {
                return BadRequest(new AuthResult()
                {
                    Errors = new List<string> { "Email already exists." },
                    Result = false
                });
            }

            //Create user
            var user = new IdentityUser()
            {
                UserName = request.EmailAddress,
                Email = request.EmailAddress,
                EmailConfirmed = false
            };

            var isCreated = await _userManager.CreateAsync(user, request.Password);
            if (isCreated.Succeeded)
            {
                //Send Email for confirmation
                await SendVerificationEmail(user);

                return Ok(new AuthResult()
                {
                    //Token = token,
                    Result = true
                });
            }
            else
            {
                var errors = new List<string>();
                foreach (var item in isCreated.Errors)
                {
                    errors.Add(item.Description);
                }
                return BadRequest(new AuthResult()
                {
                    Errors = errors,
                    Result = false
                });
            }

            return BadRequest(new AuthResult()
            {
                Errors = new List<string> { "User couldn't be created." },
                Result = false
            });
        }

        [HttpPost("Login")]
        public async Task<IActionResult> Login([FromBody] UserLoginRequestDto request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var user = await _userManager.FindByEmailAsync(request.Email);
            if (user == null)
            {
                return BadRequest(new AuthResult()
                {
                    Errors = new List<string> { "Invalid Payload." }, //Mensaje generico para mejorar seguridad
                    Result = false
                });
            }

            if (!user.EmailConfirmed)
            {
                return BadRequest(new AuthResult()
                {
                    Errors = new List<string> { "Email needs to be confirmed." },
                    Result = false
                });
            }

            var isCorrect = await _userManager.CheckPasswordAsync(user, request.Password);
            if (!isCorrect)
            {
                return BadRequest(new AuthResult()
                {
                    Errors = new List<string> { "Invalid Credentials." },
                    Result = false
                });
            }
            //Generate JWT token
            var token = GenerateJwtTokenAsync(user);
            return Ok(token);
        }

        [HttpPost("RefreshToken")]
        public async Task<IActionResult> RefreshToken([FromBody] TokenRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new AuthResult
                {
                    Errors = new List<string> { "Invalid parameters." },
                    Result = false
                });
            }

            var result = VerifyAndGenerateTokenAsync(request);

            if (result == null)
            {
                return BadRequest(new AuthResult()
                {
                    Errors = new List<string> { "Invalid token." },
                    Result = false
                });
            }
            return Ok(result);
        }

        [HttpGet("ConfirmEmail")]
        public async Task<IActionResult> ConfirmEmail(string userId, string code)
        {
            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(code))
            {
                return BadRequest(new AuthResult()
                {
                    Errors = new List<string> { "Invalid email confirmation request." },
                    Result = false
                });
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                return NotFound($"Unable to load user with Id '{userId}'.");
            }

            code = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));

            var result = await _userManager.ConfirmEmailAsync(user, code);

            var status = result.Succeeded ? "Thank you for confirming your email." 
                                            : "There has been an error confirming your email.";

            return Ok(status);
        }

        private async Task<AuthResult> GenerateJwtTokenAsync(IdentityUser user)
        {
            var tokenHandler = new JwtSecurityTokenHandler();
            var key = Encoding.UTF8.GetBytes(_jwtConfig.Secret);
            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new System.Security.Claims.ClaimsIdentity(new[]
                {
                    new System.Security.Claims.Claim("Id", user.Id),
                    new System.Security.Claims.Claim(JwtRegisteredClaimNames.Sub, user.Email),
                    new System.Security.Claims.Claim(JwtRegisteredClaimNames.Email, user.Email),
                    new System.Security.Claims.Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                    new System.Security.Claims.Claim(JwtRegisteredClaimNames.Iat, DateTime.Now.ToUniversalTime().ToString())
                }),
                Expires = DateTime.UtcNow.Add(_jwtConfig.ExpiryTime),
                SigningCredentials = new SigningCredentials(
                    new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature)
            };
            var token = tokenHandler.CreateToken(tokenDescriptor);
            var jwtToken = tokenHandler.WriteToken(token);

            var refreshToken = new RefreshToken
            {
                JwtId = token.Id,
                Token = RandomGenerator.GenerateRandomString(23),
                AddedDate = DateTime.UtcNow,
                ExpiryDate = DateTime.UtcNow.AddDays(30), // Set expiry for 7 days
                IsRevoked = false,                               
                IsUsed = false,
                UserId = user.Id,
            };

            await _context.RefreshTokens.AddAsync(refreshToken);
            await _context.SaveChangesAsync();

            return new AuthResult
            {
                Token = jwtToken,
                RefreshToken = refreshToken.Token,
                Result = true
            };
        }

        private async Task SendVerificationEmail(IdentityUser user)
        {
            var vertificationcode = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            vertificationcode = WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(vertificationcode));

            var callbackUrl = $"{Request.Scheme}://{Request.Host}{Url.Action("ConfirmEmail", "Authentication", 
                new { userId = user.Id, code = vertificationcode })}";

            var emailBody = $"Please confirm your account by <a href='{HtmlEncoder.Default.Encode(callbackUrl)}'>clicking here</a>.";

            await _emailSender.SendEmailAsync(user.Email, "Confirm your email", emailBody);
        }

        private async Task<AuthResult> VerifyAndGenerateTokenAsync(TokenRequest request)
        {
            var tokenHandler = new JwtSecurityTokenHandler();
            try
            {
                _tokenValidationParameters.ValidateLifetime = false; //We don't care about the token's expiration date here

                var tokenInVerification = tokenHandler.ValidateToken(request.Token, _tokenValidationParameters, out var validatedToken);

                if (validatedToken is JwtSecurityToken jwtSecurityToken)
                {
                    var result = jwtSecurityToken.Header.Alg.Equals(SecurityAlgorithms.HmacSha256,
                        StringComparison.InvariantCultureIgnoreCase);

                    if (!result || tokenInVerification == null)
                        throw new Exception("Invalid token");
                }

                var utcExpirationDate = long.Parse(tokenInVerification.Claims.FirstOrDefault(x => x.Type == JwtRegisteredClaimNames.Exp).Value);

                var expiryDate = DateTimeOffset.FromUnixTimeSeconds(utcExpirationDate).UtcDateTime;

                if (expiryDate < DateTime.UtcNow)
                    throw new Exception("Token expired");

                var storedToken = await _context.RefreshTokens.FirstOrDefaultAsync(x => x.Token == request.RefreshToken);
                    
                if (storedToken == null)
                    throw new Exception("Invalid token");

                if (storedToken.IsUsed || storedToken.IsRevoked)
                    throw new Exception("Invalid token");

                var jti = tokenInVerification.Claims.FirstOrDefault(x => x.Type == JwtRegisteredClaimNames.Jti).Value;

                if (jti != storedToken.JwtId)
                    throw new Exception("Invalid token");

                if (expiryDate < DateTime.UtcNow)
                    throw new Exception("Token expired");

                storedToken.IsUsed = true;
                _context.RefreshTokens.Update(storedToken);
                await _context.SaveChangesAsync();

                var dbUser = await _userManager.FindByIdAsync(storedToken.UserId);

                return await GenerateJwtTokenAsync(dbUser);

            }
            catch (Exception e)
            {
                var message = e.Message == "Invalid token" || e.Message == "Token expired" 
                    ? e.Message
                    : "Internal Server Error";

                return new AuthResult()
                {
                    Errors = new List<string> { message },
                    Result = false
                };
            }
        }
    }    
}
