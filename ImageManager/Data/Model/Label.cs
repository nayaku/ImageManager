using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace ImageManager.Data.Model
{
    [Index(nameof(Name), IsUnique = true)]
    public class Label
    {
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }
        [Required]
        public required string Name { get; set; }
        [Required]
        public int Num { get; set; }
        public string NumToString => "(" + Num + ")";
        [NotMapped]
        public bool IsEdit { get; set; }
        public override bool Equals(object? obj)
        {
            return obj is Label label && label.Name == Name;
        }

        public override int GetHashCode()
        {
            return Name.GetHashCode();
        }
    }
}
