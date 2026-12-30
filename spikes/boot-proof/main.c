#include "SMSlib.h"
#ifdef TARGET_GG
#define X0 48
#define Y0 24
#else
#define X0 0
#define Y0 0
#endif
__at(0xD000) volatile unsigned char px;
__at(0xD001) volatile unsigned char frames;
__at(0xD002) volatile unsigned char magic;
__at(0xD003) volatile unsigned char banked;
extern const unsigned char bankdata[];
const unsigned char solid[32]={255,0,0,0,255,0,0,0,255,0,0,0,255,0,0,0,255,0,0,0,255,0,0,0,255,0,0,0,255,0,0,0};
void main(void){unsigned int k;
 SMS_VRAMmemsetW(0,0,16384);
 SMS_loadTiles(solid,1,32);
#ifdef TARGET_GG
 GG_setBGPaletteColor(0,RGB(1,2,6));GG_setSpritePaletteColor(1,RGB(15,12,4));
#else
 SMS_setBGPaletteColor(0,RGB(0,1,2));SMS_setSpritePaletteColor(1,RGB(3,3,1));
#endif
 SMS_useFirstHalfTilesforSprites(1);
 SMS_mapROMBank(2);banked=bankdata[5];
 px=X0+40;magic=0xA5;SMS_displayOn();
 for(;;){SMS_waitForVBlank();SMS_copySpritestoSAT();k=SMS_getKeysStatus();if(k&PORT_A_KEY_RIGHT)px++;frames++;SMS_initSprites();SMS_addSprite(px,Y0+60,1);}
}
SMS_EMBED_SEGA_ROM_HEADER(9999,0);
SMS_EMBED_SDSC_HEADER(0,1,2026,12,30,"proof","proof","boot proof");
