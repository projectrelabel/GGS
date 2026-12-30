#include "emu2413.h"
static YM2413_OPLL ctx;
void YM2413Init(void){} void YM2413ResetChip(void){} int YM2413Update(void){return 0;}
void YM2413Write(unsigned int a,unsigned int v){ if(!(a&1)) ctx.address=(unsigned char)v; } unsigned int YM2413Read(void){return 0;}
unsigned char*YM2413GetContextPtr(void){return (unsigned char*)&ctx;} unsigned int YM2413GetContextSize(void){return sizeof ctx;} void YM2413ValidateContext(void){}
