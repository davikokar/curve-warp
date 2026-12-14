#pragma once
#include "PIFilter.h"

bool canTransfer(const FilterRecord& record);
int16 transfer(FilterRecord& record, bool invert);
