import { FLAG_COLORS } from "./productTags";

// Flag slot: solid pill in the top-right corner of the image.
const ProductTagTop = ({ tag }) => {
  return (
    <span className={`${FLAG_COLORS[tag.category]} flex h-[22px] items-center rounded-sm px-2 text-xs font-extrabold tracking-[0.02em] text-on-tag`}>
      {tag.text}
    </span>
  )
}

export default ProductTagTop
