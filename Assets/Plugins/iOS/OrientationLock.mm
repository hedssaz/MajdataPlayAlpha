#import <UIKit/UIKit.h>
#include "UI/UnityViewControllerBase.h"
#include "UnityAppController.h"

static bool s_locked = false;

@implementation UnityDefaultViewController (OrientationLock)

- (BOOL)prefersInterfaceOrientationLocked
{
    return s_locked;
}

@end

extern "C" void MajSetInterfaceOrientationLocked(bool locked)
{
    s_locked = locked;
    if (@available(iOS 26.0, *))
        [GetAppController().rootViewController setNeedsUpdateOfPrefersInterfaceOrientationLocked];
}
