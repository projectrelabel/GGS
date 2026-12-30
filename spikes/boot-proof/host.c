#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "libretro.h"
static int right,fmt; static unsigned W,H,pitch; static unsigned char fb[1<<20];
static bool env(unsigned c,void*d){if(c==RETRO_ENVIRONMENT_SET_PIXEL_FORMAT){fmt=*(int*)d;return 1;}return 0;}
static void vid(const void*d,unsigned w,unsigned h,size_t p){if(d&&p*h<=sizeof fb){W=w;H=h;pitch=p;memcpy(fb,d,p*h);}}
static void a1(int16_t l,int16_t r){} static size_t ab(const int16_t*d,size_t n){return n;} static void poll(void){}
static int16_t st(unsigned p,unsigned d,unsigned i,unsigned id){if(p||d!=RETRO_DEVICE_JOYPAD)return 0;if(id==RETRO_DEVICE_ID_JOYPAD_MASK)return right<<RETRO_DEVICE_ID_JOYPAD_RIGHT;return id==RETRO_DEVICE_ID_JOYPAD_RIGHT&&right;}
int main(int c,char**v){FILE*f=fopen(v[1],"rb");static unsigned char rom[1<<20];size_t n=fread(rom,1,sizeof rom,f);
 unsigned hdr=0x7ff0,sum=0;printf("%s size=%zu hdr=%.8s sum=%02x%02x prod/ver=%02x%02x%02x region/size=%02x\n",v[1],n,rom+hdr,rom[hdr+11],rom[hdr+10],rom[hdr+12],rom[hdr+13],rom[hdr+14],rom[hdr+15]);
 if((rom[hdr+15]&15)==12){for(unsigned i=0;i<0x7ff0;i++)sum+=rom[i];printf(" checksum over 32K: %04x\n",sum&0xffff);}
 retro_set_environment(env);retro_set_video_refresh(vid);retro_set_audio_sample(a1);retro_set_audio_sample_batch(ab);retro_set_input_poll(poll);retro_set_input_state(st);retro_init();
 struct retro_game_info g={v[1],rom,n,0};if(!retro_load_game(&g)){puts(" LOAD FAIL");return 1;}
 unsigned char*r=retro_get_memory_data(RETRO_MEMORY_SYSTEM_RAM);
 for(int i=0;i<120;i++)retro_run();int x0=r[0x1000],f0=r[0x1001];right=1;for(int i=0;i<20;i++)retro_run();right=0;
 printf(" magic=%02x banked=%02x px %d->%d frames %d->%d video %ux%u fmt=%d\n",r[0x1002],r[0x1003],x0,r[0x1000],f0,r[0x1001],W,H,fmt);
 FILE*o=fopen(v[2],"wb");fprintf(o,"P6 %u %u 255\n",W,H);for(unsigned y=0;y<H;y++)for(unsigned x=0;x<W;x++){unsigned char q[3];if(fmt==1){unsigned char*p=fb+y*pitch+x*4;q[0]=p[2];q[1]=p[1];q[2]=p[0];}else{unsigned s=*(unsigned short*)(fb+y*pitch+x*2);q[0]=(s>>11)<<3;q[1]=((s>>5)&63)<<2;q[2]=(s&31)<<3;}fwrite(q,1,3,o);}
 return !(r[0x1002]==0xA5&&r[0x1003]==0x5C&&r[0x1000]>x0);}
