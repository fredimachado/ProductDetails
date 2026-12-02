using ProductDetails.Domain.Tags;

namespace ProductDetails.Domain.Exceptions;

public sealed class InvalidTagCategoryException(TagCategory category)
    : DomainException($"Tag {category} cannot be changed by an admin. Allowed: New, BestSeller, Clearance.");
