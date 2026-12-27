#import <QuartzCore/QuartzCore.h>
#import "PlayerLoopGuard.h"
#import "UI/UnityView.h"
#import "UnityAppController+Rendering.h"
#include "Unity/UnityInternalInterface.h"

// The display link of the system starts each frame of the game. If it stops, or the engine stays paused, the picture is
// frozen, while the app itself still works. A frame can also take seconds while a song is loaded. Then the main thread is
// busy and these checks do not run either, so only checks without any frame between them count.

typedef void (*GuardLogCallback)(const char*);

static const NSTimeInterval kCheckSeconds = 1;
static const int kChecksWithoutFrame = 3;

static GuardLogCallback s_log;

static void Log(NSString* text)
{
    if (s_log != NULL)
        s_log(text.UTF8String);
    else
        NSLog(@"[PlayerLoopGuard] %@", text);
}

extern "C" void MajSetPlayerLoopLog(GuardLogCallback callback)
{
    s_log = callback;
}

@implementation PlayerLoopGuard
{
    NSTimer* _checks;
    int _frames;
    int _checkedFrames;
    int _checksWithoutFrame;
    BOOL _isInFrame;
}

- (void)repaint
{
    BOOL wasInFrame = _isInFrame;
    _isInFrame = YES;
    [super repaint];
    _isInFrame = wasInFrame;
    if (!wasInFrame && !UnityIsPaused() && !self.unityView.skipRendering)
        _frames++;
}

- (void)applicationWillResignActive:(UIApplication*)application
{
    // The engine would take its own pause for one of the game, and would not continue afterwards.
    if (self.didResignActive)
    {
        Log(@"Will leave the front again, ignored");
        return;
    }
    [super applicationWillResignActive:application];
}

- (void)applicationDidEnterBackground:(UIApplication*)application
{
    Log(@"In the background");
    [super applicationDidEnterBackground:application];
}

- (void)applicationWillEnterForeground:(UIApplication*)application
{
    Log(@"Leaves the background");
    [super applicationWillEnterForeground:application];
}

- (void)applicationDidBecomeActive:(UIApplication*)application
{
    [super applicationDidBecomeActive:application];
    _checksWithoutFrame = 0;
    if (_checks != nil)
        return;
    __weak PlayerLoopGuard* guard = self;
    _checks = [NSTimer timerWithTimeInterval:kCheckSeconds repeats:YES block:^(NSTimer* timer) { [guard checkFrames]; }];
    [[NSRunLoop mainRunLoop] addTimer:_checks forMode:NSRunLoopCommonModes];
}

- (void)checkFrames
{
    BOOL isInFront = !self.didResignActive && self.engineLoadState >= kUnityEngineLoadStateAppReady &&
        UIApplication.sharedApplication.applicationState == UIApplicationStateActive;
    if (!isInFront || _frames != _checkedFrames)
    {
        if (isInFront && _checksWithoutFrame >= kChecksWithoutFrame)
            Log(@"The game runs again");
        _checkedFrames = _frames;
        _checksWithoutFrame = 0;
        return;
    }
    _checksWithoutFrame++;
    if (_checksWithoutFrame % kChecksWithoutFrame != 0)
        return;

    BOOL isMetalLink = self.unityUsesMetalDisplayLink;
    BOOL isLinkPaused = isMetalLink ? self.unityMetalDisplayLink.paused : self.unityDisplayLink.paused;
    Log([NSString stringWithFormat:@"No frame for %.0f s: engine paused %d, display link %@ paused %d, rendering skipped %d, inside a frame %d",
        _checksWithoutFrame * kCheckSeconds, UnityIsPaused(), isMetalLink ? @"Metal" : @"CA", isLinkPaused, self.unityView.skipRendering, _isInFrame]);
    if (_isInFrame)
    {
        // Something in the frame handles events of the system while it waits.
        if (_checksWithoutFrame == kChecksWithoutFrame)
            Log([[NSThread callStackSymbols] componentsJoinedByString:@"\n"]);
        return;
    }
    // One thing at a time, so that the log shows what helped.
    if (UnityIsPaused())
        UnitySetPlayerPause(kUnityPauseModeResume, kPauseFlagSetEngineRunState | kPauseFlagSchedulePauseMessage);
    else if (self.unityView.skipRendering)
        self.unityView.skipRendering = NO;
    else if (isLinkPaused)
        [self unpauseDisplayLink];
    else if (isMetalLink)
        [self switchToCADisplayLink];
    else
    {
        [self destroyDisplayLink];
        [self createDisplayLink];
    }
}

@end

// Bit 0: low power mode. The rest: the thermal state.
extern "C" int MajGetSystemLimits()
{
    NSProcessInfo* process = NSProcessInfo.processInfo;
    return (process.lowPowerModeEnabled ? 1 : 0) | ((int)process.thermalState << 1);
}

extern "C" int MajGetMaximumFrameRate()
{
    return (int)UIScreen.mainScreen.maximumFramesPerSecond;
}
