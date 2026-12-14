/////////////////////////////////////////////////////////////////////////////////////////////////////
//
// Audiokinetic Wwise generated include file. Do not edit.
//
/////////////////////////////////////////////////////////////////////////////////////////////////////

#ifndef __WWISE_IDS_H__
#define __WWISE_IDS_H__

#include <AK/SoundEngine/Common/AkTypes.h>

namespace AK
{
    namespace EVENTS
    {
        static const AkUniqueID PLAY_AMB_FOREST = 994146778U;
        static const AkUniqueID PLAY_AMB_VILLAGE = 3131519631U;
        static const AkUniqueID PLAY_DOOR_CLOSE = 2292458263U;
        static const AkUniqueID PLAY_DOOR_OPEN = 1660008929U;
        static const AkUniqueID PLAY_FOOTSTEP = 1602358412U;
        static const AkUniqueID PLAY_MUSIC_TITLE = 1121121824U;
        static const AkUniqueID PLAY_MUSIC_VILLAGE = 4125690526U;
        static const AkUniqueID PLAY_NPC_VOICE = 253233444U;
        static const AkUniqueID PLAY_SHEEP_BAA = 1014475878U;
        static const AkUniqueID PLAY_THUNDER = 3870462868U;
        static const AkUniqueID PLAY_UI_BACK = 1386224142U;
        static const AkUniqueID PLAY_UI_CONFIRM = 3022734157U;
        static const AkUniqueID PLAY_UI_MOVE = 249738436U;
        static const AkUniqueID PLAY_WEATHER = 3308884970U;
    } // namespace EVENTS

    namespace STATES
    {
        namespace SEASON
        {
            static const AkUniqueID GROUP = 3381515358U;

            namespace STATE
            {
                static const AkUniqueID AUTUMN = 4010875483U;
                static const AkUniqueID NONE = 748895195U;
                static const AkUniqueID SPRING = 1296465106U;
                static const AkUniqueID SUMMER = 3924562482U;
                static const AkUniqueID WINTER = 2965343494U;
            } // namespace STATE
        } // namespace SEASON

        namespace WEATHER
        {
            static const AkUniqueID GROUP = 317282339U;

            namespace STATE
            {
                static const AkUniqueID CLEAR = 1754255536U;
                static const AkUniqueID NONE = 748895195U;
                static const AkUniqueID RAIN = 2043403999U;
                static const AkUniqueID SNOW = 787898836U;
                static const AkUniqueID STORM = 1686739424U;
            } // namespace STATE
        } // namespace WEATHER

    } // namespace STATES

    namespace SWITCHES
    {
        namespace FOOTSTEP_SURFACE
        {
            static const AkUniqueID GROUP = 1833605183U;

            namespace SWITCH
            {
                static const AkUniqueID DIRT = 2195636714U;
                static const AkUniqueID GRASS = 4248645337U;
                static const AkUniqueID WOOD = 2058049674U;
            } // namespace SWITCH
        } // namespace FOOTSTEP_SURFACE

    } // namespace SWITCHES

    namespace GAME_PARAMETERS
    {
        static const AkUniqueID BLEAT_PITCH = 4253175392U;
        static const AkUniqueID GAME_PAUSED = 3367563548U;
        static const AkUniqueID GROUND_WETNESS = 2507455184U;
        static const AkUniqueID PLAYER_INDOOR = 1010838960U;
        static const AkUniqueID RAIN_INTENSITY = 2520241501U;
        static const AkUniqueID SNOW_COVER = 384739132U;
        static const AkUniqueID THUNDER_DISTANCE = 4086082729U;
        static const AkUniqueID TIME_OF_DAY = 207908541U;
        static const AkUniqueID VOICE_PITCH = 1990005310U;
        static const AkUniqueID VOLUME_AMBIENCE = 269715282U;
        static const AkUniqueID VOLUME_MASTER = 3695994288U;
        static const AkUniqueID VOLUME_MUSIC = 3891337659U;
        static const AkUniqueID VOLUME_SFX = 3673881719U;
        static const AkUniqueID WIND_INTENSITY = 855296609U;
    } // namespace GAME_PARAMETERS

    namespace BANKS
    {
        static const AkUniqueID INIT = 1355168291U;
        static const AkUniqueID AMB_FOREST = 1006024461U;
        static const AkUniqueID AMB_VILLAGE = 2699383670U;
        static const AkUniqueID MUSIC = 3991942870U;
        static const AkUniqueID PASTURE = 1940927925U;
        static const AkUniqueID PLAYER = 1069431850U;
        static const AkUniqueID UI = 1551306167U;
        static const AkUniqueID WEATHER = 317282339U;
    } // namespace BANKS

    namespace BUSSES
    {
        static const AkUniqueID AMBIENCE = 85412153U;
        static const AkUniqueID MAIN_AUDIO_BUS = 2246998526U;
        static const AkUniqueID MUSIC = 3991942870U;
        static const AkUniqueID SFX = 393239870U;
        static const AkUniqueID UI = 1551306167U;
        static const AkUniqueID WEATHER = 317282339U;
    } // namespace BUSSES

    namespace AUX_BUSSES
    {
        static const AkUniqueID REVERB_CLIFF = 3342813066U;
        static const AkUniqueID REVERB_FOREST = 432743731U;
    } // namespace AUX_BUSSES

    namespace AUDIO_DEVICES
    {
        static const AkUniqueID NO_OUTPUT = 2317455096U;
        static const AkUniqueID SYSTEM = 3859886410U;
    } // namespace AUDIO_DEVICES

}// namespace AK

#endif // __WWISE_IDS_H__
