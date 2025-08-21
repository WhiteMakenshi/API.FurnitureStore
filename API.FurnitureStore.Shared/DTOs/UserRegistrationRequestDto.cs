using System.ComponentModel.DataAnnotations;

namespace API.FurnitureStore.Shared.DTOs
{
    public class UserRegistrationRequestDto
    {
        [Required]
        //[MaxLength(250, ErrorMessage = "Name cannot exceed 250 characters.")]
        public string Name { get; set; }
        [Required]
        public string EmailAddress { get; set; }
        [Required]
        public string Password { get; set; }
    }
}
