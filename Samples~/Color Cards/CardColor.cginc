fixed4 CardColor(fixed4 color)
{
#if defined(CARD_BRIGHT)
    return fixed4(color.rgb, 1);
#else
    return color;
#endif
}
