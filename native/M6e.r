resource 'PiPL' (16000, "Curve Warp")
{
    {
        Kind { Filter },
        Name { "Curve Warp..." },
        Category { "Curve Warp" },
        Version { 262144 }, // Filter interface 4.0
        CodeWin64X86 { "PluginMain" },
        SupportedModes { 0, 0, 0, 8, 0, 0, 0, 0, 0, 0 },
        FilterCaseInfo
        {
          {
            inStraightData, outStraightData, 0, 0, 0, 0,
            inCantFilter, outCantFilter, 0, 0, 0, 0,
            inCantFilter, outCantFilter, 0, 0, 0, 0,
            inStraightData, outStraightData, 0, 0, worksWithBlankData, 0,
            inCantFilter, outCantFilter, 0, 0, 0, 0,
            inCantFilter, outCantFilter, 0, 0, 0, 0,
            inCantFilter, outCantFilter, 0, 0, 0, 0
          }
        },
        EnableInfo { "in (PSHOP_ImageMode, RGBMode, RGB48Mode)" }
    }
};
