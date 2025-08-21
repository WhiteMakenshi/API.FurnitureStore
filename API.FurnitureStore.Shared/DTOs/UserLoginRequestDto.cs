using System.ComponentModel.DataAnnotations;

namespace API.FurnitureStore.API.Controllers
{
    public class UserLoginRequestDto
    {
        [Required]
        public string Email { get; set; }
        [Required]
        public string Password { get; set; }
    }
}