// Offer slot: yellow deal badge under the price.
const ProductTag = ({ tag }) => {
  return (
    <span className="self-start rounded-sm bg-deal px-1.5 py-0.5 text-sm leading-[18px] font-semibold text-on-deal">
      {tag.text}
    </span>
  )
}

export default ProductTag
